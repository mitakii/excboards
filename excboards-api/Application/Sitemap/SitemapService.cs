using System.Globalization;
using System.Text;
using System.Xml;
using Application.Interfaces;
using Application.Storage;
using Domain.Dto;
using Domain.Entities;
using Domain.Interfaces;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.Options;

namespace Application.Sitemap;

public class SitemapService(
    ISitemapRepository repository,
    IFileRepository files,
    HybridCache cache,
    IOptions<SitemapOptions> options,
    TimeProvider clock)
{
    public const int MaxUrls = 50_000;
    private const string CacheKey = "sitemap:xml";
    private const string Ns = "http://www.sitemaps.org/schemas/sitemap/0.9";

    // Only indexable pages: /search (noindex) and the auth pages (robots.txt) stay out
    private const int StaticPageCount = 2;

    public async Task<byte[]> GetXmlAsync()
    {
        var minutes = Math.Max(1, options.Value.CacheMinutes);
        return await cache.GetOrCreateAsync(
            CacheKey,
            async _ => await BuildAsync(),
            new HybridCacheEntryOptions
            {
                Expiration = TimeSpan.FromMinutes(minutes),
                LocalCacheExpiration = TimeSpan.FromMinutes(minutes),
            });
    }

    private async Task<byte[]> BuildAsync()
    {
        var siteUrl = options.Value.SiteUrl.TrimEnd('/');
        if (string.IsNullOrWhiteSpace(siteUrl))
            throw new InvalidOperationException("Sitemap:SiteUrl is missing");

        var boardLimit = MaxUrls - StaticPageCount;
        var boards = await repository.GetPublishedBoardsAsync(boardLimit);
        var users = await repository.GetUsersWithPublishedBoardsAsync(boardLimit - boards.Count);

        return Render(siteUrl, boards, users, await GetWorldLastModifiedAsync());
    }

    // /world shows the running month's board: it changes whenever its scene is saved
    private async Task<DateTime?> GetWorldLastModifiedAsync()
    {
        var monthStart = WorldBoard.MonthStart(clock.GetUtcNow().UtcDateTime);
        var worldId = await repository.GetWorldBoardIdAsync(monthStart);
        if (worldId is not { } id)
            return null;

        var scene = await files.ListObjectsAsync(BoardFileKeys.Scene(id));
        return scene.Count > 0
            ? scene.Max(o => o.LastModified)
            : monthStart.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
    }

    public static byte[] Render(
        string siteUrl,
        IReadOnlyList<SitemapBoardEntry> boards,
        IEnumerable<SitemapUserEntry> users,
        DateTime? worldLastModified)
    {
        using var stream = new MemoryStream();
        var settings = new XmlWriterSettings
        {
            Encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
            Indent = true,
        };

        using (var xml = XmlWriter.Create(stream, settings))
        {
            xml.WriteStartDocument();
            xml.WriteStartElement("urlset", Ns);

            // the home page lists the latest public boards
            DateTime? homeLastModified = boards.Count > 0 ? boards.Max(b => b.Updated) : null;
            WriteUrl(xml, siteUrl + "/", homeLastModified, "daily", "1.0");
            WriteUrl(xml, siteUrl + "/world", worldLastModified, "daily", "0.8");

            foreach (var board in boards)
                WriteUrl(xml, $"{siteUrl}/boards/{board.Id}", board.Updated, null, null);

            foreach (var user in users)
                WriteUrl(xml, $"{siteUrl}/u/{Uri.EscapeDataString(user.UserName)}", user.LastBoardUpdate, null, null);

            xml.WriteEndElement();
            xml.WriteEndDocument();
        }

        return stream.ToArray();
    }

    private static void WriteUrl(XmlWriter xml, string location, DateTime? lastMod, string? changeFreq, string? priority)
    {
        xml.WriteStartElement("url", Ns);
        
        xml.WriteElementString("loc", Ns, location);
        
        if (lastMod is { } lm)
            xml.WriteElementString("lastmod", Ns,
                DateTime.SpecifyKind(lm, DateTimeKind.Utc).ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture));
        if (changeFreq is not null)
            xml.WriteElementString("changefreq", Ns, changeFreq);
        if (priority is not null)
            xml.WriteElementString("priority", Ns, priority);
        
        xml.WriteEndElement();
    }
}
