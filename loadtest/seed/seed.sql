-- Load-test seed data for excboards_loadtest. Bypasses the API (register/login are rate-limited
-- to 20/min per IP). Re-runnable: wipes everything previously seeded (lt_ prefix) first.
--
--   cd loadtest/seed
--   psql "host=192.168.100.43 port=5433 dbname=excboards_loadtest user=excb_lt" \
--     -v users=1000 -v boards_per_user=3 -v room_size=4 \
--     -f seed.sql
--
-- All variables are optional (defaults below). Writes seed-users.csv and seed-rooms.csv to the
-- current directory for the k6 / NBomber scripts.
--
-- What it creates:
--   * :users users  lt_user_00001 ...  password LoadTest123  (email lt_user_00001@loadtest.invalid)
--   * :boards_per_user boards each, half published, 0-3 tags, random likes
--   * realtime rooms: users split into groups of :room_size; the group's first user owns a
--     "room" board and the others are Editor collaborators (so useCanvasHub opens the hub)
--
-- Boards have no scene.json in MinIO yet: GET scene 404s until something saves one, so have the
-- test's setup() save an initial scene per board.
--
-- IDs are deterministic (md5 of a name), so re-seeding keeps the same user/board ids.

\set ON_ERROR_STOP on

\if :{?users}
\else
  \set users 1000
\endif
\if :{?boards_per_user}
\else
  \set boards_per_user 3
\endif
\if :{?room_size}
\else
  \set room_size 4
\endif

-- Guard: never run against anything but the load-test database
SELECT current_database() = 'excboards_loadtest' AS is_loadtest_db \gset
\if :is_loadtest_db
\else
  \echo 'Refusing to seed: connected to' :DBNAME ', expected excboards_loadtest'
  \quit
\endif

BEGIN;

-- ---------------------------------------------------------------- wipe previous seed
CREATE TEMP TABLE lt_old_users ON COMMIT DROP AS
  SELECT "Id" FROM "AspNetUsers" WHERE "UserName" LIKE 'lt\_user\_%';

-- Board children (collaborators, likes, bookmarks, thumbnails, tags) cascade from UserBoards
DELETE FROM "UserBoards"        WHERE "UserId" IN (SELECT "Id" FROM lt_old_users);
DELETE FROM "BoardLikes"        WHERE "UserId" IN (SELECT "Id" FROM lt_old_users);
DELETE FROM "BoardBookmarks"    WHERE "UserId" IN (SELECT "Id" FROM lt_old_users);
DELETE FROM "UserProjects"      WHERE "UserId" IN (SELECT "Id" FROM lt_old_users);
-- RefreshTokens, collaborator rows and Identity child rows cascade from AspNetUsers
DELETE FROM "AspNetUsers"       WHERE "Id" IN (SELECT "Id" FROM lt_old_users);
DELETE FROM "Tags"              WHERE "Name" LIKE 'lt-%';

-- ---------------------------------------------------------------- users
-- ASP.NET Identity v3 hash (PBKDF2-HMACSHA512, 100k iterations) of "LoadTest123".
-- Same hash for every user on purpose; this is test data. Note each login really runs
-- 100k PBKDF2 iterations, so login throughput is CPU-bound on the API, as in prod.
INSERT INTO "AspNetUsers" (
    "Id", "UserName", "NormalizedUserName", "Email", "NormalizedEmail", "EmailConfirmed",
    "PasswordHash", "SecurityStamp", "ConcurrencyStamp", "PhoneNumber", "PhoneNumberConfirmed",
    "TwoFactorEnabled", "LockoutEnd", "LockoutEnabled", "AccessFailedCount",
    "CreatedAtUtc", "ProfilePictureUrl", "IsBanned")
SELECT
    md5('lt-user-' || i)::uuid,
    name,
    upper(name),
    name || '@loadtest.invalid',
    upper(name || '@loadtest.invalid'),
    true,
    'AQAAAAIAAYagAAAAECiuMc1fudwG3VpJ8C3GedbTMUtrivIwxf4Ku8JsR1HaJaRCpJ49h6nn3A5yRNb/Sg==',
    upper(replace(gen_random_uuid()::text, '-', '')),
    gen_random_uuid()::text,
    NULL, false, false, NULL, true, 0,
    now() - (random() * interval '180 days'),
    '',
    false
FROM generate_series(1, :users) AS i,
     LATERAL (SELECT 'lt_user_' || lpad(i::text, 5, '0') AS name) n;

-- ---------------------------------------------------------------- tags
INSERT INTO "Tags" ("Id", "Name")
SELECT md5('lt-tag-' || t)::uuid, 'lt-' || t
FROM unnest(ARRAY['architecture', 'diagram', 'flowchart', 'wireframe', 'sketch',
                  'network', 'database', 'uml', 'mindmap', 'kubernetes']) AS t;

-- ---------------------------------------------------------------- regular boards
INSERT INTO "UserBoards" (
    "Id", "UserId", "IsPublished", "Created", "Updated", "DeletedAt", "BoardHash",
    "Name", "NormalizedName", "Description")
SELECT
    md5('lt-board-' || u || '-' || b)::uuid,
    md5('lt-user-' || u)::uuid,
    random() < 0.5,
    created,
    created + random() * (now() - created),
    NULL,
    0,
    'Load test board ' || u || '-' || b,
    lower('Load test board ' || u || '-' || b),
    'Seeded board ' || b || ' of lt_user_' || lpad(u::text, 5, '0')
FROM (
    SELECT u, b, now() - (random() * interval '90 days') AS created
    FROM generate_series(1, :users) AS u, generate_series(1, :boards_per_user) AS b
) s;

-- ---------------------------------------------------------------- realtime rooms
-- Group g = users (g-1)*room_size+1 .. g*room_size. Owner = first user in the group.
CREATE TEMP TABLE lt_rooms ON COMMIT DROP AS
SELECT g AS room_no,
       md5('lt-room-' || g)::uuid AS board_id,
       (g - 1) * :room_size + 1 AS owner_no
FROM generate_series(1, :users / :room_size) AS g;

INSERT INTO "UserBoards" (
    "Id", "UserId", "IsPublished", "Created", "Updated", "DeletedAt", "BoardHash",
    "Name", "NormalizedName", "Description")
SELECT board_id,
       md5('lt-user-' || owner_no)::uuid,
       false,
       now(), now(), NULL, 0,
       'Load test room ' || room_no,
       lower('Load test room ' || room_no),
       'Realtime collaboration room ' || room_no
FROM lt_rooms;

INSERT INTO "BoardCollaborators" ("Id", "BoardId", "UserId", "CreatedAt", "Permission")
SELECT md5('lt-collab-' || r.room_no || '-' || m)::uuid,
       r.board_id,
       md5('lt-user-' || m)::uuid,
       now(),
       1   -- PermissionLevel.Editor
FROM lt_rooms r,
     generate_series(r.owner_no + 1, r.owner_no + :room_size - 1) AS m;

-- ---------------------------------------------------------------- tags on boards
INSERT INTO "TagUserBoard" ("TagsId", "UserBoardId")
SELECT DISTINCT t."Id", b."Id"
FROM "UserBoards" b
JOIN "AspNetUsers" u ON u."Id" = b."UserId" AND u."UserName" LIKE 'lt\_user\_%'
CROSS JOIN LATERAL (
    -- references b so it is re-evaluated per board instead of once
    SELECT "Id" FROM "Tags" WHERE "Name" LIKE 'lt-%' AND b."Id" IS NOT NULL
    ORDER BY random() LIMIT floor(random() * 4)::int
) t;

-- ---------------------------------------------------------------- likes on published boards
-- ~20 likes per user, skewed towards a subset of boards so "popular" has a clear top
INSERT INTO "BoardLikes" ("Id", "UserId", "BoardId", "CreatedAt")
SELECT DISTINCT ON (liker, board) gen_random_uuid(), liker, board, now() - random() * interval '30 days'
FROM (
    SELECT md5('lt-user-' || u)::uuid AS liker,
           md5('lt-board-' || (1 + floor(power(random(), 3) * :users))::int
                 || '-' || (1 + floor(random() * :boards_per_user))::int)::uuid AS board
    FROM generate_series(1, :users) AS u, generate_series(1, 20)
) l
JOIN "UserBoards" b ON b."Id" = l.board AND b."IsPublished";

COMMIT;

ANALYZE "AspNetUsers", "UserBoards", "BoardCollaborators", "BoardLikes", "TagUserBoard", "Tags";

-- ---------------------------------------------------------------- exports for the test scripts
\copy (SELECT u."UserName" AS username, 'LoadTest123' AS password, u."Id" AS user_id, string_agg(b."Id"::text, ';' ORDER BY b."Name") AS board_ids FROM "AspNetUsers" u JOIN "UserBoards" b ON b."UserId" = u."Id" AND b."Name" LIKE 'Load test board %' WHERE u."UserName" LIKE 'lt\_user\_%' GROUP BY u."UserName", u."Id" ORDER BY u."UserName") TO 'seed-users.csv' WITH CSV HEADER

\copy (SELECT b."Id" AS board_id, string_agg(u."UserName", ';' ORDER BY u."UserName") AS members FROM "UserBoards" b JOIN "AspNetUsers" u ON u."Id" = b."UserId" OR u."Id" IN (SELECT "UserId" FROM "BoardCollaborators" c WHERE c."BoardId" = b."Id") WHERE b."Name" LIKE 'Load test room %' GROUP BY b."Id" ORDER BY b."Id") TO 'seed-rooms.csv' WITH CSV HEADER

SELECT
  (SELECT count(*) FROM "AspNetUsers"        WHERE "UserName" LIKE 'lt\_user\_%') AS users,
  (SELECT count(*) FROM "UserBoards"         WHERE "Name" LIKE 'Load test board %') AS boards,
  (SELECT count(*) FROM "UserBoards"         WHERE "Name" LIKE 'Load test room %')  AS rooms,
  (SELECT count(*) FROM "BoardCollaborators" c JOIN "UserBoards" b ON b."Id" = c."BoardId"
                                              WHERE b."Name" LIKE 'Load test room %') AS collaborators,
  (SELECT count(*) FROM "BoardLikes" l JOIN "AspNetUsers" u ON u."Id" = l."UserId"
                                              WHERE u."UserName" LIKE 'lt\_user\_%') AS likes;
