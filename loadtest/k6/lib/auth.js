import http from 'k6/http';
import { check } from 'k6';
import { BASE_URL } from './config.js';

// Auth lives in httpOnly cookies (excalidraw_* names). k6 keeps one cookie jar per VU, so a
// login here authenticates every later request this VU makes.

const JSON_HEADERS = { 'Content-Type': 'application/json' };

export function login(user) {
  const res = http.post(
    `${BASE_URL}/api/auth/login`,
    JSON.stringify({ username: user.username, password: user.password }),
    { headers: JSON_HEADERS, tags: { name: 'POST /api/auth/login', kind: 'auth' } }
  );
  const ok = check(res, { 'login 200': (r) => r.status === 200 });
  if (!ok && res.status === 429) {
    console.warn('login rate-limited: is RateLimits__Login raised in the loadtest overlay?');
  }
  return ok;
}

export function refresh() {
  const res = http.post(`${BASE_URL}/api/auth/refresh`, null, {
    tags: { name: 'POST /api/auth/refresh', kind: 'auth' },
  });
  return res.status === 200;
}

// Runs an authenticated request; on 401 (15-minute access token expired) refreshes once and
// retries. `send(params)` must perform the request with the params it is given.
export function authed(send, params) {
  const first = send({
    ...params,
    // the 401 that triggers a refresh is expected, not a failure
    responseCallback: http.expectedStatuses({ min: 200, max: 399 }, 401),
  });
  if (first.status !== 401) return first;
  if (!refresh()) return first;
  return send(params);
}
