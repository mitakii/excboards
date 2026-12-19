import { useEffect, useSyncExternalStore } from "react";
import {
  useInfiniteQuery,
  useMutation,
  useQueries,
  useQuery,
  useQueryClient,
} from "@tanstack/react-query";
import { cursorPageParams } from "@/lib/cursorPaging";
import {
  getRecentBoardIds,
  removeRecentBoard,
  subscribeRecentBoards,
} from "@/lib/recentBoards";
import * as boardsApi from "./api";

export function useCreateBoard() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({
      name,
      description,
      tags,
      scene,
    }: {
      name: string;
      description: string;
      tags: string[];
      scene: Blob;
    }) => boardsApi.createBoard(name, description, tags, scene),
    onSuccess: () =>
      queryClient.invalidateQueries({ queryKey: ["boards", "u"] }),
  });
}

export function useBoard(id: string | undefined) {
  return useQuery({
    queryKey: ["boards", id],
    queryFn: () => boardsApi.getBoard(id!),
    enabled: !!id,
  });
}

export function useBoardThumbnails(id: string | undefined) {
  return useQuery({
    queryKey: ["boards", id, "thumbnails"],
    queryFn: () => boardsApi.listBoardThumbnails(id!),
    enabled: !!id,
    // presigned download URLs expire after 10 minutes; refetching sooner would
    // only swap in new URLs and make the browser download the images again
    staleTime: 8 * 60_000,
  });
}

export function useAddBoardThumbnail(boardId: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (file: File) => boardsApi.uploadBoardThumbnail(boardId, file),
    onSuccess: () =>
      queryClient.invalidateQueries({ queryKey: ["boards", boardId] }),
  });
}

export function useDeleteBoardThumbnail(boardId: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (position: number) =>
      boardsApi.deleteBoardThumbnail(boardId, position),
    onSuccess: () =>
      queryClient.invalidateQueries({ queryKey: ["boards", boardId] }),
  });
}

export function useBoardScene(id: string | undefined) {
  return useQuery({
    queryKey: ["boards", id, "scene"],
    queryFn: () => boardsApi.getBoardScene(id!),
    enabled: !!id,
    staleTime: 0,
  });
}

export function useSaveScene() {
  return useMutation({
    mutationFn: ({
      id,
      scene,
      sceneHash,
      kind,
      base,
    }: {
      id: string;
      scene: Blob;
      sceneHash: number;
      kind?: boardsApi.SceneSaveKind;
      base?: boardsApi.SceneApiBase;
    }) => boardsApi.saveScene(id, scene, sceneHash, kind, base),
  });
}

export function useUserBoards(userId: string | undefined, pageSize: number) {
  return useInfiniteQuery({
    queryKey: ["boards", "u", userId, "owned", pageSize],
    queryFn: ({ pageParam }) => boardsApi.listUserBoards(userId!, pageParam, pageSize),
    ...cursorPageParams,
    enabled: !!userId,
  });
}

export function useUserContributedBoards(userId: string | undefined, pageSize: number) {
  return useInfiniteQuery({
    queryKey: ["boards", "u", userId, "contributed", pageSize],
    queryFn: ({ pageParam }) =>
      boardsApi.listUserContributedBoards(userId!, pageParam, pageSize),
    ...cursorPageParams,
    enabled: !!userId,
  });
}

export function useUserLikedBoards(userId: string | undefined, pageSize: number) {
  return useInfiniteQuery({
    queryKey: ["boards", "u", userId, "liked", pageSize],
    queryFn: ({ pageParam }) =>
      boardsApi.listUserLikedBoards(userId!, pageParam, pageSize),
    ...cursorPageParams,
    enabled: !!userId,
  });
}

export function useUserBoardStats(userId: string | undefined) {
  return useQuery({
    queryKey: ["boards", "u", userId, "stats"],
    queryFn: () => boardsApi.getUserBoardStats(userId!),
    enabled: !!userId,
  });
}

export function useLatestBoards(pageSize: number) {
  return useInfiniteQuery({
    queryKey: ["boards", "latest", pageSize],
    queryFn: ({ pageParam }) => boardsApi.listLatestBoards(pageParam, pageSize),
    ...cursorPageParams,
  });
}

export function usePublishBoard() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (id: string) => boardsApi.publishBoard(id),
    onSuccess: (_data, id) => {
      queryClient.invalidateQueries({ queryKey: ["boards", id] });
      queryClient.invalidateQueries({ queryKey: ["boards", "u"] });
    },
  });
}

export function useSetBoardRealtime(boardId: string) {
  const queryClient = useQueryClient();
  // exact: a prefix match would also refetch the board's scene and collaborators
  const boardKey = { queryKey: ["boards", boardId], exact: true };
  return useMutation({
    mutationFn: (enabled: boolean) => boardsApi.setBoardRealtime(boardId, enabled),
    onMutate: async (enabled) => {
      await queryClient.cancelQueries(boardKey);
      const previous = queryClient.getQueryData<boardsApi.Board>(["boards", boardId]);
      if (previous)
        queryClient.setQueryData<boardsApi.Board>(["boards", boardId], {
          ...previous,
          realtimeEnabled: enabled,
        });
      return { previous };
    },
    onError: (_err, _enabled, context) => {
      if (context?.previous)
        queryClient.setQueryData(["boards", boardId], context.previous);
    },
    onSettled: () => queryClient.invalidateQueries(boardKey),
  });
}

export function useDeleteBoard() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (id: string) => boardsApi.deleteBoard(id),
    onSuccess: (_data, id) => {
      removeRecentBoard(id);
      queryClient.removeQueries({ queryKey: ["boards", id] });
      // every list the board could be in: profile tabs + stats, latest, search, bookmarks
      queryClient.invalidateQueries({
        predicate: ({ queryKey: [root, scope] }) =>
          (root === "boards" && (scope === "u" || scope === "latest")) ||
          root === "search" ||
          root === "bookmarks",
      });
    },
  });
}

export function useUpdateBoard() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({
      id,
      name,
      description,
      tags,
    }: {
      id: string;
      name: string;
      description: string;
      tags: string[];
    }) => boardsApi.updateBoard(id, { name, description, tags }),
    onSuccess: (_data, variables) => {
      queryClient.invalidateQueries({ queryKey: ["boards", variables.id] });
      queryClient.invalidateQueries({ queryKey: ["boards", "u"] });
    },
  });
}

export function useBoardCollaborators(id: string | undefined) {
  return useQuery({
    queryKey: ["boards", id, "collaborators"],
    queryFn: () => boardsApi.getBoardCollaborators(id!),
    enabled: !!id,
  });
}

export function useAddCollaborator(boardId: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({
      userId,
      permission,
    }: {
      userId: string;
      permission?: number;
    }) => boardsApi.addCollaborator(boardId, userId, permission),
    onSuccess: () =>
      queryClient.invalidateQueries({
        queryKey: ["boards", boardId, "collaborators"],
      }),
  });
}

export function useUpdateCollaborator(boardId: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({
      userId,
      permission,
    }: {
      userId: string;
      permission: number;
    }) => boardsApi.updateCollaborator(boardId, userId, permission),
    onSuccess: () =>
      queryClient.invalidateQueries({
        queryKey: ["boards", boardId, "collaborators"],
      }),
  });
}

export function useRemoveCollaborator(boardId: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (userId: string) =>
      boardsApi.removeCollaborator(boardId, userId),
    onSuccess: () =>
      queryClient.invalidateQueries({
        queryKey: ["boards", boardId, "collaborators"],
      }),
  });
}

export function useRecentBoards() {
  const ids = useSyncExternalStore(subscribeRecentBoards, getRecentBoardIds);
  const results = useQueries({
    queries: ids.map((id) => ({
      queryKey: ["boards", id],
      queryFn: () => boardsApi.getBoard(id),
      retry: false,
      staleTime: 60_000,
    })),
  });

  const staleIds = ids.filter((_, i) => results[i]?.isError).join(",");
  useEffect(() => {
    if (staleIds) staleIds.split(",").forEach(removeRecentBoard);
  }, [staleIds]);

  return ids
    .map((_, i) => results[i]?.data)
    .filter((board): board is boardsApi.Board => board != null);
}
