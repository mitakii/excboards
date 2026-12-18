// Shared settings. Everything can be overridden with -e NAME=value (or env vars).

export const BASE_URL = (__ENV.BASE_URL || 'https://api.lt.home.arpa').replace(/\/$/, '');
export const PROFILE = __ENV.PROFILE || 'smoke';
export const ELEMENTS = parseInt(__ENV.ELEMENTS || '50', 10); // elements per seeded scene

// Self-signed Traefik default cert on the loadtest ingress
// RESOLVE=api.lt.home.arpa=192.168.100.240 maps the hostname without an /etc/hosts entry
const RESOLVE = __ENV.RESOLVE ? Object.fromEntries([__ENV.RESOLVE.split('=')]) : undefined;

export const baseOptions = {
  insecureSkipTLSVerify: true,
  // k6 empties each VU's cookie jar before every iteration by default. Auth lives in cookies and
  // editors log in once per VU, so keep the jar (the login scenario clears its own).
  noCookiesReset: true,
  ...(RESOLVE ? { hosts: RESOLVE } : {}),
  // keep summary trend columns useful for latency work
  summaryTrendStats: ['avg', 'med', 'p(90)', 'p(95)', 'p(99)', 'max'],
};

// Minimal CSV parser for the seed exports (no quoted fields in them).
// `open()` must run in the init context of the main script, so scripts pass the text in.
export function parseCsv(text) {
  const lines = text.split(/\r?\n/).filter((l) => l.length > 0);
  const header = lines.shift().split(',');
  return lines.map((line) => {
    const cols = line.split(',');
    const row = {};
    header.forEach((h, i) => (row[h] = cols[i]));
    return row;
  });
}

// seed-users.csv: username,password,user_id,board_ids(;-separated)
export function parseUsers(text) {
  return parseCsv(text).map((r) => ({
    username: r.username,
    password: r.password,
    userId: r.user_id,
    boardIds: r.board_ids ? r.board_ids.split(';') : [],
  }));
}

// seed-rooms.csv: board_id,members(;-separated, owner first)
export function parseRooms(text) {
  return parseCsv(text).map((r) => ({ boardId: r.board_id, members: r.members.split(';') }));
}

export const SEED_DIR = __ENV.SEED_DIR || '../seed';
