// Run once after seeding (loadtest/seed/seed.sql): logs in every seeded user and saves an
// initial scene to each of their boards and to the rooms they own, so the load scripts never
// hit 404 on GET scene.
//
//   k6 run loadtest/k6/prime.js
//
// Needs RateLimits__Login raised in the loadtest overlay (1000 logins from one IP).
// Saves per user stay well under the 60/min scene-save limit.
import { check } from 'k6';
import exec from 'k6/execution';
import { SharedArray } from 'k6/data';
import { baseOptions, parseUsers, parseRooms, SEED_DIR, ELEMENTS } from './lib/config.js';
import { login } from './lib/auth.js';
import { newScene, saveScene } from './lib/scene.js';

const users = new SharedArray('users', () => parseUsers(open(`${SEED_DIR}/seed-users.csv`)));
// owner (first member) -> room board ids
const roomsByOwner = new SharedArray('roomsByOwner', () => {
  const map = {};
  for (const r of parseRooms(open(`${SEED_DIR}/seed-rooms.csv`))) {
    (map[r.members[0]] = map[r.members[0]] || []).push(r.boardId);
  }
  return [map];
});

export const options = {
  ...baseOptions,
  scenarios: {
    prime: {
      executor: 'shared-iterations',
      vus: parseInt(__ENV.VUS || '20', 10),
      // PRIME_LIMIT=15 primes only the first 15 users (handy while login is still 20/min per IP)
      iterations: Math.min(users.length, parseInt(__ENV.PRIME_LIMIT || String(users.length), 10)),
      maxDuration: '30m',
    },
  },
  thresholds: {
    checks: ['rate>0.99'],
  },
};

export default function () {
  const user = users[exec.scenario.iterationInTest];
  if (!login(user)) return;

  const boards = user.boardIds.concat(roomsByOwner[0][user.username] || []);
  for (const boardId of boards) {
    const res = saveScene(boardId, newScene(ELEMENTS));
    check(res, { 'scene saved': (r) => r.status === 200 });
  }
}
