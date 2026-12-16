import { useState } from "react";
import { Link } from "react-router-dom";
import { LoadMore } from "@/components/LoadMore";
import { Badge } from "@/components/ui/badge";
import { getErrorMessage } from "@/lib/api";
import { flattenCursorPages } from "@/lib/cursorPaging";
import { ADMIN_ACTIONS, type AdminAction, type AdminAuditEntry } from "../api";
import { useAdminAudit } from "../queries";
import { AdminSelect, AdminToolbar, ListState } from "./AdminToolbar";
import { formatDate } from "../utils";

const ACTION_LABELS: Record<AdminAction, string> = {
  BanUser: "Banned user",
  UnbanUser: "Unbanned user",
  ForceLogout: "Signed user out",
  GrantAdmin: "Granted admin",
  RevokeAdmin: "Revoked admin",
  EditBoardOverview: "Edited board overview",
  EditBoardScene: "Edited board canvas",
  PublishBoard: "Published board",
  UnpublishBoard: "Unpublished board",
  DeleteBoard: "Deleted board",
  RestoreBoard: "Restored board",
  TransferBoard: "Transferred board",
  AddCollaborator: "Added collaborator",
  UpdateCollaborator: "Changed collaborator",
  RemoveCollaborator: "Removed collaborator",
};

const ACTION_OPTIONS = [
  { value: "", label: "All actions" },
  ...ADMIN_ACTIONS.map((a) => ({ value: a, label: ACTION_LABELS[a] })),
] as const;

function Target({ entry }: { entry: AdminAuditEntry }) {
  const name = entry.targetName ?? "(gone)";
  const to =
    entry.targetType === "User" ? `/admin/users/${entry.targetId}` : `/boards/${entry.targetId}`;
  return (
    <Link to={to} className="font-medium hover:underline">
      {name}
    </Link>
  );
}

/** targetId pins the log to one user or board (used on the admin user page). */
export function AdminAuditTab({ targetId }: { targetId?: string }) {
  const [action, setAction] = useState<AdminAction | "">("");
  const audit = useAdminAudit({ action: action || undefined, targetId });
  const { items, total } = flattenCursorPages(audit.data, (e) => e.id);

  return (
    <div className="flex flex-col gap-3">
      <AdminToolbar>
        <AdminSelect
          label="Action filter"
          value={action}
          onChange={setAction}
          options={ACTION_OPTIONS}
        />
      </AdminToolbar>

      <ListState
        loading={audit.isLoading}
        error={audit.isError ? getErrorMessage(audit.error, "Failed to load the audit log.") : null}
        empty={items.length === 0}
        emptyMessage="No admin actions yet."
      />

      {items.length > 0 && (
        <ul className="flex flex-col divide-y rounded-lg border">
          {items.map((entry, i) => (
            <li key={entry.id} data-list-index={i} className="flex flex-col gap-0.5 px-3 py-2.5 text-sm">
              <div className="flex flex-wrap items-center gap-1.5">
                <Link to={`/admin/users/${entry.adminId}`} className="font-medium hover:underline">
                  {entry.adminUsername || "unknown admin"}
                </Link>
                <Badge variant="secondary">{ACTION_LABELS[entry.action] ?? entry.action}</Badge>
                <Target entry={entry} />
                <span className="ml-auto text-xs text-muted-foreground">{formatDate(entry.createdAt)}</span>
              </div>
              {entry.reason && <p className="text-muted-foreground">Reason: {entry.reason}</p>}
              {entry.details && (
                <code className="truncate text-xs text-muted-foreground">{entry.details}</code>
              )}
            </li>
          ))}
        </ul>
      )}

      <LoadMore
        shown={items.length}
        total={total}
        hasMore={audit.hasNextPage}
        loading={audit.isFetchingNextPage}
        onLoadMore={() => audit.fetchNextPage()}
        pagesLoaded={audit.data?.pages.length ?? 0}
      />
    </div>
  );
}
