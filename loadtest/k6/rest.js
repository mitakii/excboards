// REST load test for the excboards API. Three scenarios run side by side:
//   browse  - anonymous visitors: latest feed + paging, board pages, scenes, thumbnails, search
//   editors - logged-in seed users editing their boards: debounced scene saves, file uploads
//             through presigned URLs (RustFS), likes/bookmarks, profile pages
//   login   - steady trickle of logins (PBKDF2-bound, measured separately)
//
//   PROFILE=smoke|load|stress k6 run loadtest/k6/rest.js
//
// Run loadtest/k6/prime.js once first so every board has a scene.
import http from 'k6/http';
import { check, group, sleep } from 'k6';
import exec from 'k6/execution';
import { SharedArray } from 'k6/data';
import { BASE_URL, PROFILE, ELEMENTS, SEED_DIR, baseOptions, parseUsers } from './lib/config.js';
import { login, authed } from './lib/auth.js';
import { loadElements, mutate, newScene, saveScene } from './lib/scene.js';

const users = new SharedArray('users', () => parseUsers(open(`${SEED_DIR}/seed-users.csv`)));

// The last LOGIN_POOL users are reserved for the login scenario; editors use the rest.
const LOGIN_POOL = Math.min(100, Math.floor(users.length / 10));
const EDITOR_POOL = users.length - LOGIN_POOL;

const UPLOAD_BYTES = parseInt(__ENV.UPLOAD_BYTES || String(200 * 1024), 10);
const FILE_IDS_PER_BOARD = 20; // reused, so boards stay under the 100-file quota

const PROFILES = {
  smoke: {
    browse: { executor: 'constant-vus', vus: 1, duration: '1m' },
    editors: { executor: 'constant-vus', vus: 2, duration: '1m' },
    login: { executor: 'constant-arrival-rate', rate: 6, timeUnit: '1m', duration: '1m', preAllocatedVUs: 1 },
  },
  load: {
    browse: {
      executor: 'constant-arrival-rate', rate: 20, timeUnit: '1s', duration: '10m',
      preAllocatedVUs: 50, maxVUs: 300,
    },
    editors: {
      executor: 'ramping-vus', startVUs: 0,
      stages: [{ duration: '2m', target: 200 }, { duration: '8m', target: 200 }, { duration: '30s', target: 0 }],
      gracefulRampDown: '10s',
    },
    login: { executor: 'constant-arrival-rate', rate: 1, timeUnit: '1s', duration: '10m', preAllocatedVUs: 5, maxVUs: 30 },
  },
  stress: {
    browse: {
      executor: 'ramping-arrival-rate', startRate: 10, timeUnit: '1s', preAllocatedVUs: 100, maxVUs: 1000,
      stages: [{ duration: '5m', target: 60 }, { duration: '5m', target: 150 }, { duration: '5m', target: 150 }],
    },
    editors: {
      executor: 'ramping-vus', startVUs: 0,
      stages: [
        { duration: '5m', target: Math.min(400, EDITOR_POOL) },
        { duration: '5m', target: EDITOR_POOL },
        { duration: '5m', target: EDITOR_POOL },
      ],
      gracefulRampDown: '10s',
    },
    login: { executor: 'ramping-arrival-rate', startRate: 1, timeUnit: '1s', preAllocatedVUs: 10, maxVUs: 100,
      stages: [{ duration: '10m', target: 5 }, { duration: '5m', target: 5 }] },
  },
};

// Capacity search: every editor held for the whole run while anonymous browsing climbs in
// plateaus (30 s ramp + 2 min hold each). loadtest/k6/analyze.py splits the results by plateau.
export const MAX_STEPS = [100, 250, 500, 800, 1200, 1800, 2500];
const maxBrowseStages = MAX_STEPS.flatMap((t) => [
  { duration: '30s', target: t },
  { duration: '2m', target: t },
]);
const MAX_DURATION_S = MAX_STEPS.length * 150;
PROFILES.max = {
  browse: {
    executor: 'ramping-arrival-rate', startRate: 20, timeUnit: '1s',
    preAllocatedVUs: 500, maxVUs: 5000, stages: maxBrowseStages,
  },
  editors: {
    executor: 'ramping-vus', startVUs: 0,
    stages: [{ duration: '2m', target: EDITOR_POOL }, { duration: `${MAX_DURATION_S - 120}s`, target: EDITOR_POOL }],
    gracefulRampDown: '10s',
  },
  login: {
    executor: 'constant-arrival-rate', rate: 2, timeUnit: '1s', duration: `${MAX_DURATION_S}s`,
    preAllocatedVUs: 10, maxVUs: 200,
  },
};

// Capacity steps: editors and anonymous browsing grow together (same mix as PROFILE=load:
// 10 browse iterations/s per 100 editors), 30 s ramp + 90 s hold per step.
// Analyze with: python3 -I loadtest/k6/analyze.py results/capacity.html --steps <CAP_STEPS> --step-seconds 120
export const CAP_STEPS = (__ENV.CAP_STEPS || '100,200,300,400,500,600,700,800,900')
  .split(',').map((n) => Math.min(parseInt(n, 10), EDITOR_POOL));
const CAP_BROWSE_PER_EDITOR = parseFloat(__ENV.CAP_BROWSE_PER_EDITOR || '0.1');
// CAP_BROWSE: optional comma list of browse iterations/s per step (overrides CAP_BROWSE_PER_EDITOR);
// a shorter CAP_STEPS list repeats its last value, so CAP_STEPS=900 CAP_BROWSE=100,200,300 holds 900 editors.
const CAP_BROWSE = __ENV.CAP_BROWSE ? __ENV.CAP_BROWSE.split(',').map(Number) : null;
const CAP_LEN = Math.max(CAP_STEPS.length, CAP_BROWSE ? CAP_BROWSE.length : 0);
const capAt = (list, i) => list[Math.min(i, list.length - 1)];
const capStages = (value) => Array.from({ length: CAP_LEN }, (_, i) => i).flatMap((i) => [
  { duration: '30s', target: Math.round(value(capAt(CAP_STEPS, i), i)) },
  { duration: '90s', target: Math.round(value(capAt(CAP_STEPS, i), i)) },
]);
const CAP_DURATION_S = CAP_LEN * 120;
PROFILES.capacity = {
  browse: {
    executor: 'ramping-arrival-rate', startRate: 1, timeUnit: '1s',
    preAllocatedVUs: 100, maxVUs: 5000, stages: capStages((e, i) => (CAP_BROWSE ? capAt(CAP_BROWSE, i) : Math.max(1, e * CAP_BROWSE_PER_EDITOR))),
  },
  editors: { executor: 'ramping-vus', startVUs: 0, stages: capStages((e) => e), gracefulRampDown: '10s' },
  login: {
    executor: 'constant-arrival-rate', rate: 1, timeUnit: '1s', duration: `${CAP_DURATION_S}s`,
    preAllocatedVUs: 10, maxVUs: 200,
  },
};

const profile = PROFILES[PROFILE];
if (!profile) throw new Error(`Unknown PROFILE "${PROFILE}" (smoke | load | stress | max | capacity)`);

const SLO_THRESHOLDS = {
  http_req_failed: ['rate<0.01'],
  checks: ['rate>0.99'],
  'http_req_duration{kind:read}': ['p(95)<500'],
  'http_req_duration{kind:save}': ['p(95)<1000'],
  'http_req_duration{kind:auth}': ['p(95)<1500'],
  'http_req_duration{kind:storage}': ['p(95)<2000'],
};

export const options = {
  ...baseOptions,
  scenarios: {
    browse: { ...profile.browse, exec: 'browse' },
    editors: { ...profile.editors, exec: 'editors' },
    login: { ...profile.login, exec: 'loginOnly' },
  },
  thresholds: PROFILE === 'max' || PROFILE === 'capacity'
    ? {
        ...SLO_THRESHOLDS,
        // the max run is meant to break the SLOs; only stop once the API is clearly falling over
        http_req_failed: [{ threshold: 'rate<0.2', abortOnFail: true, delayAbortEval: '1m' }],
      }
    : SLO_THRESHOLDS,
};

const rand = (n) => Math.floor(Math.random() * n);
const pick = (arr) => arr[rand(arr.length)];
const read = (name) => ({ tags: { name, kind: 'read' } });

// ------------------------------------------------------------------------------------- browse
const SEARCH_TERMS = ['load', 'test', 'board', 'room', 'board 1', 'test board 2'];

export function browse() {
  let page;
  group('feed', () => {
    const res = http.get(`${BASE_URL}/api/boards/latest?pageSize=10`, read('GET /api/boards/latest'));
    check(res, { 'latest 200': (r) => r.status === 200 });
    page = res.status === 200 ? res.json() : null;

    // follow the cursor a few pages, like infinite scroll
    let cursor = page && page.nextCursor;
    for (let i = rand(4); i > 0 && cursor; i--) {
      const next = http.get(
        `${BASE_URL}/api/boards/latest?pageSize=10&cursor=${encodeURIComponent(cursor)}`,
        read('GET /api/boards/latest?cursor')
      );
      check(next, { 'latest page 200': (r) => r.status === 200 });
      cursor = next.status === 200 ? next.json().nextCursor : null;
    }
  });

  // paged responses are {result, nextCursor, totalCount} (CursorPage ToResponse)
  const boards = (page && page.result) || [];
  if (boards.length > 0) {
    http.post(
      `${BASE_URL}/api/thumbnail/batch`,
      JSON.stringify({ boardIds: boards.map((b) => b.id) }),
      { headers: { 'Content-Type': 'application/json' }, ...read('POST /api/thumbnail/batch') }
    );

    group('board page', () => {
      const board = pick(boards);
      check(http.get(`${BASE_URL}/api/boards/${board.id}`, read('GET /api/boards/{id}')), {
        'board 200': (r) => r.status === 200,
      });
      check(http.get(`${BASE_URL}/api/boards/${board.id}/scene`, read('GET /api/boards/{id}/scene')), {
        'scene 200': (r) => r.status === 200,
      });

      if (Math.random() < 0.3 && board.ownerId) {
        http.get(`${BASE_URL}/api/user/${board.ownerId}`, read('GET /api/user/{id}'));
        http.get(`${BASE_URL}/api/boards/u/${board.ownerId}?pageSize=10`, read('GET /api/boards/u/{id}'));
        http.get(`${BASE_URL}/api/boards/u/${board.ownerId}/stats`, read('GET /api/boards/u/{id}/stats'));
      }
    });
  }

  if (Math.random() < 0.3) {
    group('search', () => {
      const q = encodeURIComponent(pick(SEARCH_TERMS));
      const kind = pick(['board', 'tag', 'user']);
      const term = kind === 'tag' ? 'lt-' : kind === 'user' ? 'lt_user_0' : q;
      check(http.get(`${BASE_URL}/api/search/${kind}?query=${term}&pageSize=10`, read(`GET /api/search/${kind}`)), {
        'search 200': (r) => r.status === 200,
      });
    });
  }

  sleep(0.5 + Math.random());
}

// ------------------------------------------------------------------------------------ editors
// Per-VU state survives across iterations: one VU = one user's editing session.
let me = null;
const scenes = {};

export function editors() {
  if (!me) {
    const user = users[(exec.vu.idInTest - 1) % EDITOR_POOL];
    if (!login(user)) {
      sleep(5);
      return;
    }
    me = user;
  }
  if (me.boardIds.length === 0) return;

  const boardId = pick(me.boardIds);
  if (!scenes[boardId]) scenes[boardId] = loadElements(boardId) || newScene(ELEMENTS);

  group('edit + save', () => {
    mutate(scenes[boardId], 1 + rand(5));
    const res = saveScene(boardId, scenes[boardId]);
    check(res, { 'save 200': (r) => r.status === 200 });
    if (res.status === 429) sleep(5); // over the 60/min per-user limit; back off like a client would
  });

  if (Math.random() < 0.05) uploadFile(boardId);
  if (Math.random() < 0.1) social();
  if (Math.random() < 0.1) ownPages(boardId);

  // frontend debounce is 3 s after the last change; real editors pause longer between bursts
  sleep(3 + Math.random() * 3);
}

function uploadFile(boardId) {
  group('upload', () => {
    const fileId = `lt${rand(FILE_IDS_PER_BOARD)}`;
    const res = authed(
      (p) => http.post(
        `${BASE_URL}/api/boards/${boardId}/uploadUrl`,
        JSON.stringify({ fileId, size: UPLOAD_BYTES, mimeType: 'image/png' }),
        p
      ),
      { headers: { 'Content-Type': 'application/json' }, tags: { name: 'POST /api/boards/{id}/uploadUrl', kind: 'read' } }
    );
    if (!check(res, { 'uploadUrl 200': (r) => r.status === 200 })) return;

    // the endpoint returns the presigned URL as plain text (tolerate a JSON string too)
    const url = String(res.body).trim().replace(/^"|"$/g, '');
    // Content-Type and Content-Length are signed, so the body must be exactly UPLOAD_BYTES
    const put = http.put(url, 'x'.repeat(UPLOAD_BYTES), {
      headers: { 'Content-Type': 'image/png' },
      tags: { name: 'PUT presigned upload', kind: 'storage' },
    });
    check(put, { 'presigned PUT 200': (r) => r.status === 200 });
  });
}

function social() {
  group('like + bookmark', () => {
    const res = http.get(`${BASE_URL}/api/boards/latest?pageSize=10`, read('GET /api/boards/latest'));
    if (res.status !== 200) return;
    const other = (res.json().result || []).find((b) => b.ownerId !== me.userId);
    if (!other) return;

    const call = (method, path, name) =>
      authed((p) => http.request(method, `${BASE_URL}${path}`, null, p), { tags: { name, kind: 'save' } });

    check(call('PUT', `/api/likes/${other.id}`, 'PUT /api/likes/{id}'), { 'like ok': (r) => r.status < 300 });
    check(call('DELETE', `/api/likes/${other.id}`, 'DELETE /api/likes/{id}'), { 'unlike ok': (r) => r.status < 300 });
    check(call('PUT', `/api/bookmarks/${other.id}`, 'PUT /api/bookmarks/{id}'), { 'bookmark ok': (r) => r.status < 300 });
    check(call('DELETE', `/api/bookmarks/${other.id}`, 'DELETE /api/bookmarks/{id}'), { 'unbookmark ok': (r) => r.status < 300 });
  });
}

function ownPages(boardId) {
  group('own pages', () => {
    const get = (path, name) => authed((p) => http.get(`${BASE_URL}${path}`, p), read(name));
    get(`/api/boards/u/${me.userId}?pageSize=10`, 'GET /api/boards/u/{id}');
    get(`/api/boards/u/${me.userId}/contributed?pageSize=10`, 'GET /api/boards/u/{id}/contributed');
    get(`/api/boards/${boardId}/collaborators`, 'GET /api/boards/{id}/collaborators');
    get('/api/bookmarks?pageSize=10', 'GET /api/bookmarks');
  });
}

// -------------------------------------------------------------------------------------- login
export function loginOnly() {
  const user = users[EDITOR_POOL + rand(LOGIN_POOL)];
  // fresh jar per attempt, so every iteration is a cold login
  http.cookieJar().clear(BASE_URL);
  login(user);
}
