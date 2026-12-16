import { useState } from "react";
import { Link } from "react-router-dom";
import { LoadMore } from "@/components/LoadMore";
import { Badge } from "@/components/ui/badge";
import { getErrorMessage } from "@/lib/api";
import { flattenCursorPages } from "@/lib/cursorPaging";
import type { AdminBoard, AdminBoardFilter } from "../api";
import { useAdminBoards } from "../queries";
import {
  AdminSearchInput,
  AdminSelect,
  AdminToolbar,
  ListState,
} from "./AdminToolbar";
import { BoardActionsMenu } from "./BoardActionsMenu";
import { formatDate, useDebouncedValue } from "../utils";

const FILTERS = [
  { value: "All", label: "All boards" },
  { value: "Published", label: "Published" },
  { value: "Private", label: "Private" },
  { value: "BannedOwner", label: "Banned owner" },
  { value: "Deleted", label: "Deleted" },
] as const satisfies readonly { value: AdminBoardFilter; label: string }[];

function BoardBadges({ board }: { board: AdminBoard }) {
  const danger = "border-destructive/40 text-destructive";
  return (
    <>
      {board.deletedAt ? (
        <Badge variant="outline" className={danger}>
          Deleted {formatDate(board.deletedAt)}
        </Badge>
      ) : board.isPublished ? (
        <Badge variant="secondary">Published</Badge>
      ) : (
        <Badge variant="outline">Private</Badge>
      )}
      {board.ownerBanned && (
        <Badge variant="outline" className={danger}>
          Owner banned
        </Badge>
      )}
    </>
  );
}

/** ownerId pins the list to one user (used on the admin user page). */
export function AdminBoardsTab({ ownerId }: { ownerId?: string }) {
  const [query, setQuery] = useState("");
  const [filter, setFilter] = useState<AdminBoardFilter>("All");
  const boards = useAdminBoards(useDebouncedValue(query.trim()), filter, ownerId);
  const { items, total } = flattenCursorPages(boards.data, (b) => b.id);

  return (
    <div className="flex flex-col gap-3">
      <AdminToolbar>
        <AdminSearchInput
          value={query}
          onChange={setQuery}
          placeholder={ownerId ? "Search board name" : "Search board or owner"}
        />
        <AdminSelect label="Board filter" value={filter} onChange={setFilter} options={FILTERS} />
      </AdminToolbar>

      <ListState
        loading={boards.isLoading}
        error={boards.isError ? getErrorMessage(boards.error, "Failed to load boards.") : null}
        empty={items.length === 0}
        emptyMessage="No boards match."
      />

      {items.length > 0 && (
        <ul className="flex flex-col divide-y rounded-lg border">
          {items.map((board, i) => (
            <li key={board.id} data-list-index={i} className="flex items-center gap-3 px-3 py-2.5">
              <div className="min-w-0 flex-1">
                <div className="flex flex-wrap items-center gap-1.5">
                  {board.deletedAt ? (
                    <span className="truncate font-medium text-muted-foreground">{board.name}</span>
                  ) : (
                    <Link to={`/boards/${board.id}`} className="truncate font-medium hover:underline">
                      {board.name}
                    </Link>
                  )}
                  <BoardBadges board={board} />
                </div>
                <p className="truncate text-xs text-muted-foreground">
                  by{" "}
                  <Link to={`/admin/users/${board.ownerId}`} className="hover:underline">
                    {board.ownerUsername || "unknown"}
                  </Link>{" "}
                  · {board.collaboratorCount} collaborators · {board.likesCount} likes · updated{" "}
                  {formatDate(board.updated)}
                </p>
              </div>
              <BoardActionsMenu board={board} />
            </li>
          ))}
        </ul>
      )}

      <LoadMore
        shown={items.length}
        total={total}
        hasMore={boards.hasNextPage}
        loading={boards.isFetchingNextPage}
        onLoadMore={() => boards.fetchNextPage()}
        pagesLoaded={boards.data?.pages.length ?? 0}
      />
    </div>
  );
}
