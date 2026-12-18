# Load tests

Runs against the isolated loadtest stack (`deploy/loadtest/`, namespace `excboards-loadtest`),
never prod. Run the load generator from a LAN machine that is **not** a k8s node.

| Path | What |
|---|---|
| `seed/seed.sql` | Seeds users, boards, rooms and likes straight into `excboards_loadtest`; writes `seed-users.csv` / `seed-rooms.csv` |
| `k6/prime.js` | One-off: saves an initial scene to every seeded board |
| `k6/rest.js` | REST load: `browse` (anonymous), `editors` (scene saves, presigned uploads, likes), `login` |
| `nbomber/` | SignalR `CanvasHub` load: real .NET client, rooms of 4 broadcasting at 40 ms ticks |

## Setup (once)

1. Deploy the stack (see the header of `deploy/loadtest/kustomization.yaml`). The API image
   must include configurable `RateLimits`; the overlay raises the login/register limits, because
   all virtual users share one IP.
2. Point the load generator at the ingress:
   `echo "192.168.100.240 api.lt.home.arpa" | sudo tee -a /etc/hosts`
3. Seed and prime:
   ```bash
   # from loadtest/seed/, so the exported CSVs land next to seed.sql
   (cd loadtest/seed && psql "host=192.168.100.43 port=5433 dbname=excboards_loadtest user=excb_lt" -f seed.sql)
   k6 run loadtest/k6/prime.js
   ```
   Re-seeding wipes every `lt_` user and board; prime again afterwards.

## k6 (REST)

```bash
k6 run -e PROFILE=smoke  loadtest/k6/rest.js   # 1 min, a few VUs: does everything work?
k6 run -e PROFILE=load   loadtest/k6/rest.js   # 10 min: 20 browse it/s, 200 editors, 1 login/s
k6 run -e PROFILE=stress loadtest/k6/rest.js   # 15 min ramp: up to 150 browse it/s, 900 editors
```

Options (`-e NAME=value`): `BASE_URL` (default `https://api.lt.home.arpa`), `SEED_DIR`
(default `../seed`, relative to the script), `ELEMENTS` (elements per primed scene, default 50),
`UPLOAD_BYTES` (default 200 KB).

Keeping results:
```bash
mkdir -p loadtest/k6/results
K6_WEB_DASHBOARD=true K6_WEB_DASHBOARD_EXPORT=loadtest/k6/results/load.html \
  k6 run -e PROFILE=load --summary-export loadtest/k6/results/load.json loadtest/k6/rest.js
```
While a run is going, the web dashboard is at http://localhost:5665.

Thresholds (the run fails if any is broken): errors < 1%, checks > 99%, p95 of reads < 500 ms,
saves < 1 s, auth < 1.5 s, presigned storage PUTs < 2 s. Requests are tagged `kind`
(read/save/auth/storage) and `name` (route template) for filtering.

Things to keep in mind:
- Editors back off on 429: scene saves stay limited to 60/min per user, as in prod.
- Every login runs 100k PBKDF2 iterations. The `login` scenario measures that cost on its own;
  editors log in once per VU.
- Presigned uploads go straight to RustFS (`kind:storage`), so they measure storage, not the API.

## NBomber (SignalR)

```bash
ROOMS=2   MEMBERS=4 DURATION=60  dotnet run -c Release --project loadtest/nbomber   # smoke
ROOMS=100 MEMBERS=4 DURATION=600 dotnet run -c Release --project loadtest/nbomber   # 400 connections
ROOMS=250 MEMBERS=4 DURATION=900 dotnet run -c Release --project loadtest/nbomber   # all seeded rooms
```

Each member logs in, connects to `/hubs/canvas` over WebSockets, sends `JoinRoom`, then loops:
a drawing burst (10–40 `BroadcastElements` calls, 40 ms apart), a 3 s debounce, a scene PUT,
then an idle pause.

Other env vars: `BASE_URL`, `SEED_DIR`, `BURST_TICKS_MIN/MAX`, `BROADCAST_INTERVAL_MS`,
`IDLE_MIN/IDLE_MAX` (seconds), `SAVE=false` (hub traffic only), `INSECURE=false` (when the
certificate is real).

Reports go to `reports/` under the directory you run it from: an HTML/Markdown NBomber report
with the `connect`, `broadcast` and `save_scene` steps, and `fanout-latency.md`, the time from a
send to every other member's `ElementsUpdated`, which is the number collaborators actually feel.
The custom counters `elements_updated_received`, `hub_reconnects` and `hub_errors` appear in the
report's metrics section.

Room members are API-level editors, so these broadcasts also exercise the hub's cached
edit-permission check and the Redis backplane (2 API replicas).

## While a test runs

- API: `kubectl -n excboards-loadtest top pods`, and `dotnet-counters` in the API pod for
  thread pool and GC.
- Postgres (192.168.100.43): `pg_stat_activity` connection count vs `Maximum Pool Size=40` x 2 replicas.
- Hangfire sweeps in the workers pod can land mid-run; check its logs when you see a spike.
