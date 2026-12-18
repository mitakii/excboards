using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;

namespace Excboards.LoadTest;

/// <summary>
/// One seeded user in one room: logged-in HttpClient + CanvasHub connection sharing a cookie
/// container (the .NET equivalent of the frontend's withCredentials: true).
/// </summary>
public sealed class RoomMember : IAsyncDisposable
{
    private readonly Config _config;
    private readonly Guid _boardId;
    private readonly CookieContainer _cookies = new();
    private readonly HttpClient _http;
    private readonly List<Dictionary<string, object?>> _elements;
    private HubConnection? _hub;

    public string Username { get; }

    public RoomMember(Config config, Guid boardId, string username)
    {
        _config = config;
        _boardId = boardId;
        Username = username;
        _http = new HttpClient(CreateHandler(), disposeHandler: true) { BaseAddress = new Uri(config.BaseUrl + "/") };
        _elements = Enumerable.Range(0, 30).Select(_ => SceneElements.Create()).ToList();
    }

    private HttpClientHandler CreateHandler()
    {
        var handler = new HttpClientHandler { CookieContainer = _cookies, UseCookies = true };
        if (_config.Insecure)
            handler.ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator;
        return handler;
    }

    public async Task LoginAsync(CancellationToken ct)
    {
        using var res = await _http.PostAsJsonAsync("api/auth/login",
            new { username = Username, password = _config.Password }, ct);
        if (!res.IsSuccessStatusCode)
            throw new InvalidOperationException($"login {Username}: {(int)res.StatusCode}");
    }

    public async Task ConnectAsync(LatencyRecorder fanout, Action onReceived, Action onReconnect, CancellationToken ct)
    {
        _hub = new HubConnectionBuilder()
            .WithUrl($"{_config.BaseUrl}/hubs/canvas", o =>
            {
                o.Transports = HttpTransportType.WebSockets;
                o.Cookies = _cookies; // auth cookies + Traefik sticky cookie from negotiate
                if (_config.Insecure)
                {
                    o.HttpMessageHandlerFactory = h =>
                    {
                        if (h is HttpClientHandler c)
                            c.ServerCertificateCustomValidationCallback =
                                HttpClientHandler.DangerousAcceptAnyServerCertificateValidator;
                        return h;
                    };
                    o.WebSocketConfiguration = ws => ws.RemoteCertificateValidationCallback = (_, _, _, _) => true;
                }
            })
            .WithAutomaticReconnect()
            .Build();

        _hub.On<List<JsonElement>>("ElementsUpdated", elements =>
        {
            onReceived();
            foreach (var el in elements)
            {
                if (el.TryGetProperty("customData", out var cd) && cd.TryGetProperty("sentAt", out var sentAt)
                    && sentAt.TryGetInt64(out var ts))
                    fanout.RecordSince(ts);
            }
        });
        _hub.On<long, string>("SceneSaved", (_, _) => { });
        _hub.Reconnecting += _ => { onReconnect(); return Task.CompletedTask; };
        // the server forgets group membership on reconnect, so join again
        _hub.Reconnected += async _ => await _hub.InvokeAsync("JoinRoom", _boardId);

        await _hub.StartAsync(ct);
        await _hub.InvokeAsync("JoinRoom", _boardId, ct);
    }

    /// <summary>Sends 1-3 changed elements; completes when the hub method has run on the server.</summary>
    public async Task<int> BroadcastAsync(CancellationToken ct)
    {
        var changed = SceneElements.Mutate(_elements, 1 + Random.Shared.Next(3));
        var sentAt = LatencyRecorder.Now();
        foreach (var el in changed)
            el["customData"] = new Dictionary<string, object?> { ["sentAt"] = sentAt };

        await _hub!.InvokeAsync("BroadcastElements", _boardId, changed, ct);
        return changed.Count;
    }

    /// <summary>Debounced full-scene save, like BoardCanvas.tsx performSave. Returns bytes sent.</summary>
    public async Task<(HttpStatusCode Status, long Bytes)> SaveSceneAsync(CancellationToken ct)
    {
        var json = JsonSerializer.Serialize(new
        {
            type = "excalidraw",
            version = 2,
            source = "excboards-loadtest",
            elements = _elements,
            appState = new { viewBackgroundColor = "#ffffff" },
            files = new { },
        });
        var bytes = Encoding.UTF8.GetBytes(json);
        var scene = new ByteArrayContent(bytes);
        scene.Headers.ContentType = new MediaTypeHeaderValue("application/json");

        using var form = new MultipartFormDataContent
        {
            { scene, "Scene", "scene.json" },
            { new StringContent(Random.Shared.NextInt64(1, long.MaxValue).ToString()), "SceneHash" },
            { new StringContent("Incremental"), "Kind" },
        };
        using var res = await _http.PutAsync($"api/boards/{_boardId}/scene", form, ct);
        return (res.StatusCode, bytes.Length);
    }

    public async ValueTask DisposeAsync()
    {
        if (_hub is not null)
        {
            try { await _hub.InvokeAsync("LeaveRoom", _boardId); } catch { /* shutting down */ }
            await _hub.DisposeAsync();
        }
        _http.Dispose();
    }
}

/// <summary>Excalidraw-shaped elements as dictionaries, so property names go over the wire verbatim.</summary>
public static class SceneElements
{
    private static readonly string[] Types = ["rectangle", "ellipse", "diamond", "arrow"];

    public static Dictionary<string, object?> Create()
    {
        var r = Random.Shared;
        return new Dictionary<string, object?>
        {
            ["id"] = Guid.NewGuid().ToString("N")[..21],
            ["type"] = Types[r.Next(Types.Length)],
            ["x"] = r.Next(2000),
            ["y"] = r.Next(2000),
            ["width"] = 50 + r.Next(300),
            ["height"] = 50 + r.Next(200),
            ["angle"] = 0,
            ["strokeColor"] = "#1e1e1e",
            ["backgroundColor"] = "transparent",
            ["fillStyle"] = "solid",
            ["strokeWidth"] = 2,
            ["strokeStyle"] = "solid",
            ["roughness"] = 1,
            ["opacity"] = 100,
            ["groupIds"] = Array.Empty<string>(),
            ["frameId"] = null,
            ["roundness"] = null,
            ["seed"] = r.Next(),
            ["version"] = 1,
            ["versionNonce"] = r.Next(),
            ["isDeleted"] = false,
            ["boundElements"] = null,
            ["updated"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            ["link"] = null,
            ["locked"] = false,
        };
    }

    /// <summary>Drags a few elements (bumping version/versionNonce) and returns them.</summary>
    public static List<Dictionary<string, object?>> Mutate(List<Dictionary<string, object?>> elements, int count)
    {
        var r = Random.Shared;
        var changed = new List<Dictionary<string, object?>>(count);
        for (var i = 0; i < count; i++)
        {
            var el = elements[r.Next(elements.Count)];
            el["x"] = (int)el["x"]! + r.Next(-20, 21);
            el["y"] = (int)el["y"]! + r.Next(-20, 21);
            el["version"] = (int)el["version"]! + 1;
            el["versionNonce"] = r.Next();
            el["updated"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            if (!changed.Contains(el)) changed.Add(el);
        }
        return changed;
    }
}
