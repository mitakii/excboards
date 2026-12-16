import { useState } from "react";
import { Link } from "react-router-dom";
import { LoadMore } from "@/components/LoadMore";
import { Avatar, AvatarFallback, AvatarImage } from "@/components/ui/avatar";
import { Badge } from "@/components/ui/badge";
import { getErrorMessage } from "@/lib/api";
import { flattenCursorPages } from "@/lib/cursorPaging";
import type { AdminUser, AdminUserFilter } from "../api";
import { useAdminUsers } from "../queries";
import {
  AdminSearchInput,
  AdminSelect,
  AdminToolbar,
  ListState,
} from "./AdminToolbar";
import { UserActionsMenu } from "./UserActionsMenu";
import { formatDate, useDebouncedValue } from "../utils";

const FILTERS = [
  { value: "All", label: "All users" },
  { value: "Banned", label: "Banned" },
  { value: "Admins", label: "Admins" },
] as const satisfies readonly { value: AdminUserFilter; label: string }[];

export function UserStatusBadges({ user }: { user: AdminUser }) {
  return (
    <>
      {user.isAdmin && <Badge>Admin</Badge>}
      {user.isBanned && (
        <Badge
          variant="outline"
          className="border-destructive/40 text-destructive"
          title={user.banReason ?? undefined}
        >
          Banned{user.bannedUntil ? ` until ${formatDate(user.bannedUntil)}` : ""}
        </Badge>
      )}
    </>
  );
}

export function AdminUsersTab() {
  const [query, setQuery] = useState("");
  const [filter, setFilter] = useState<AdminUserFilter>("All");
  const users = useAdminUsers(useDebouncedValue(query.trim()), filter);
  const { items, total } = flattenCursorPages(users.data, (u) => u.userId);

  return (
    <div className="flex flex-col gap-3">
      <AdminToolbar>
        <AdminSearchInput value={query} onChange={setQuery} placeholder="Search username or email" />
        <AdminSelect label="User filter" value={filter} onChange={setFilter} options={FILTERS} />
      </AdminToolbar>

      <ListState
        loading={users.isLoading}
        error={users.isError ? getErrorMessage(users.error, "Failed to load users.") : null}
        empty={items.length === 0}
        emptyMessage="No users match."
      />

      {items.length > 0 && (
      <ul className="flex flex-col divide-y rounded-lg border">
        {items.map((user, i) => (
          <li key={user.userId} data-list-index={i} className="flex items-center gap-3 px-3 py-2.5">
            <Avatar>
              {user.profilePictureUrl && <AvatarImage src={user.profilePictureUrl} />}
              <AvatarFallback>{user.username.slice(0, 2).toUpperCase()}</AvatarFallback>
            </Avatar>
            <div className="min-w-0 flex-1">
              <div className="flex flex-wrap items-center gap-1.5">
                <Link to={`/admin/users/${user.userId}`} className="truncate font-medium hover:underline">
                  {user.username}
                </Link>
                <UserStatusBadges user={user} />
              </div>
              <p className="truncate text-xs text-muted-foreground">
                {user.email} · {user.boardCount} boards · joined {formatDate(user.createdAtUtc)}
              </p>
            </div>
            <UserActionsMenu user={user} />
          </li>
        ))}
      </ul>
      )}

      <LoadMore
        shown={items.length}
        total={total}
        hasMore={users.hasNextPage}
        loading={users.isFetchingNextPage}
        onLoadMore={() => users.fetchNextPage()}
        pagesLoaded={users.data?.pages.length ?? 0}
      />
    </div>
  );
}
