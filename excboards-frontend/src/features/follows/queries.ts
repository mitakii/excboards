import { useCallback } from "react";
import { useInfiniteQuery, useQuery, useQueryClient } from "@tanstack/react-query";
import { cursorPageParams } from "@/lib/cursorPaging";
import { createDebouncedToggle } from "@/lib/debouncedToggle";
import * as followsApi from "./api";
import type { FollowStats } from "./api";

const statsKey = (userId: string) => ["follows", userId, "stats"];

export function useFollowStats(userId: string | undefined) {
  return useQuery({
    queryKey: statsKey(userId!),
    queryFn: () => followsApi.getFollowStats(userId!),
    enabled: !!userId,
  });
}

const toggleFollow = createDebouncedToggle((userId, follow) =>
  follow ? followsApi.followUser(userId) : followsApi.unfollowUser(userId)
);

export function useToggleFollow() {
  const queryClient = useQueryClient();

  return useCallback(
    (userId: string, follow: boolean, onError?: (err: unknown) => void) =>
      toggleFollow(userId, follow, {
        apply: (value) =>
          queryClient.setQueryData<FollowStats>(statsKey(userId), (stats) =>
            !stats || stats.isFollowing === value
              ? stats
              : {
                  ...stats,
                  isFollowing: value,
                  followerCount: Math.max(0, stats.followerCount + (value ? 1 : -1)),
                }
          ),
        // others follow too; take the server's numbers once our clicks have settled
        onSuccess: (stats, isLatest) => {
          if (isLatest) queryClient.setQueryData(statsKey(userId), stats);
        },
        onError,
        onSettled: () => {
          queryClient.invalidateQueries({
            predicate: ({ queryKey: [root, id, kind] }) =>
              root === "follows" &&
              // their followers list, and any "following" list (ours included)
              ((id === userId && kind === "followers") ||
                kind === "following" ||
                // our own followingCount moved; the target's stats were just set from the response
                (kind === "stats" && id !== userId)),
          });
          queryClient.invalidateQueries({ queryKey: ["boards", "following"] });
        },
      }),
    [queryClient]
  );
}

export function useFollowUsers(userId: string, kind: "followers" | "following", enabled: boolean) {
  return useInfiniteQuery({
    queryKey: ["follows", userId, kind],
    queryFn: ({ pageParam }) => followsApi.listFollowUsers(userId, kind, pageParam, 20),
    ...cursorPageParams,
    enabled,
  });
}

/** Keyed under "boards" so like/bookmark cache patches reach these cards too. */
export function useFollowingFeed(pageSize: number) {
  return useInfiniteQuery({
    queryKey: ["boards", "following", pageSize],
    queryFn: ({ pageParam }) => followsApi.listFollowingFeed(pageParam, pageSize),
    ...cursorPageParams,
  });
}
