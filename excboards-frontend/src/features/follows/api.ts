import { api, type CursorEnvelope } from "@/lib/api";
import type { Board } from "@/features/boards/api";

/** Mirrors backend Application.Dto.FollowStatsDto. */
export interface FollowStats {
  followerCount: number;
  followingCount: number;
  /** null when anonymous or on your own profile. */
  isFollowing: boolean | null;
}

/** Mirrors backend Application.Dto.FollowUserDto. */
export interface FollowUser {
  userId: string;
  username: string;
  profilePictureUrl: string;
  followedAt: string;
}

export async function getFollowStats(userId: string) {
  const res = await api.get<FollowStats>(`/api/follows/${userId}`);
  return res.data;
}

/** Idempotent: following an already followed user is a no-op. Returns fresh stats. */
export async function followUser(userId: string) {
  const res = await api.put<FollowStats>(`/api/follows/${userId}`);
  return res.data;
}

export async function unfollowUser(userId: string) {
  const res = await api.delete<FollowStats>(`/api/follows/${userId}`);
  return res.data;
}

export async function listFollowUsers(
  userId: string,
  kind: "followers" | "following",
  cursor: string | undefined,
  pageSize: number
) {
  const res = await api.get<CursorEnvelope<FollowUser>>(`/api/follows/${userId}/${kind}`, {
    params: { cursor, pageSize },
  });
  return res.data;
}

/** Published boards of the people you follow, newest published first. */
export async function listFollowingFeed(cursor: string | undefined, pageSize: number) {
  const res = await api.get<CursorEnvelope<Board>>("/api/boards/following", {
    params: { cursor, pageSize },
  });
  return res.data;
}
