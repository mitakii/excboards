import {
  useInfiniteQuery,
  useMutation,
  useQuery,
  useQueryClient,
  type QueryClient,
} from "@tanstack/react-query";
import { cursorPageParams } from "@/lib/cursorPaging";
import * as adminApi from "./api";

const ADMIN_KEY = ["admin"];

/**
 * Admin actions change what other lists show (banned owners' boards disappear,
 * deleted/restored boards move), so refresh admin data and every public board list.
 */
function invalidateAfterModeration(queryClient: QueryClient) {
  queryClient.invalidateQueries({ queryKey: ADMIN_KEY });
  queryClient.invalidateQueries({
    predicate: ({ queryKey: [root] }) =>
      root === "boards" || root === "search" || root === "bookmarks",
  });
}

export function useAdminStats() {
  return useQuery({
    queryKey: [...ADMIN_KEY, "stats"],
    queryFn: adminApi.getStats,
  });
}

export function useAdminUsers(
  query: string,
  filter: adminApi.AdminUserFilter
) {
  return useInfiniteQuery({
    queryKey: [...ADMIN_KEY, "users", { query, filter }],
    queryFn: ({ pageParam }) => adminApi.listUsers({ query, filter }, pageParam),
    ...cursorPageParams,
  });
}

export function useAdminUser(userId: string | undefined) {
  return useQuery({
    queryKey: [...ADMIN_KEY, "user", userId],
    queryFn: () => adminApi.getUser(userId!),
    enabled: !!userId,
  });
}

export function useAdminBoards(
  query: string,
  filter: adminApi.AdminBoardFilter,
  ownerId?: string
) {
  return useInfiniteQuery({
    queryKey: [...ADMIN_KEY, "boards", { query, filter, ownerId }],
    queryFn: ({ pageParam }) =>
      adminApi.listBoards({ query, filter, ownerId }, pageParam),
    ...cursorPageParams,
  });
}

export function useAdminAudit(params: {
  action?: adminApi.AdminAction;
  targetId?: string;
}) {
  return useInfiniteQuery({
    queryKey: [...ADMIN_KEY, "audit", params],
    queryFn: ({ pageParam }) => adminApi.listAudit(params, pageParam),
    ...cursorPageParams,
  });
}

function useModeration<TVars>(fn: (vars: TVars) => Promise<void>) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: fn,
    onSuccess: () => invalidateAfterModeration(queryClient),
  });
}

export const useBanUser = () =>
  useModeration((v: { userId: string; reason: string; until: string | null }) =>
    adminApi.banUser(v.userId, v.reason, v.until)
  );

export const useUnbanUser = () =>
  useModeration((userId: string) => adminApi.unbanUser(userId));

export const useForceLogout = () =>
  useModeration((userId: string) => adminApi.forceLogout(userId));

export const useSetAdminRole = () =>
  useModeration((v: { userId: string; grant: boolean }) =>
    adminApi.setAdminRole(v.userId, v.grant)
  );

export const useSetBoardPublished = () =>
  useModeration((v: { boardId: string; published: boolean }) =>
    adminApi.setBoardPublished(v.boardId, v.published)
  );

export const useAdminDeleteBoard = () =>
  useModeration((v: { boardId: string; reason?: string }) =>
    adminApi.deleteBoard(v.boardId, v.reason)
  );

export const useRestoreBoard = () =>
  useModeration((boardId: string) => adminApi.restoreBoard(boardId));

export const useTransferBoard = () =>
  useModeration((v: { boardId: string; newOwnerId: string }) =>
    adminApi.transferBoard(v.boardId, v.newOwnerId)
  );
