import { Link, useParams } from "react-router-dom";
import { ArrowLeftIcon } from "lucide-react";
import { NotFound } from "@/components/NotFound";
import { Avatar, AvatarFallback, AvatarImage } from "@/components/ui/avatar";
import { Button } from "@/components/ui/button";
import { Card, CardContent } from "@/components/ui/card";
import { Spinner } from "@/components/ui/spinner";
import { getErrorMessage, isNotFoundError } from "@/lib/api";
import { profilePath } from "@/lib/routes";
import { usePageMeta } from "@/lib/usePageMeta";
import { AdminAuditTab } from "./components/AdminAuditTab";
import { AdminBoardsTab } from "./components/AdminBoardsTab";
import { UserStatusBadges } from "./components/AdminUsersTab";
import { UserActionsMenu } from "./components/UserActionsMenu";
import { useAdminUser } from "./queries";
import { formatDate } from "./utils";

function Row({ label, children }: { label: string; children: React.ReactNode }) {
  return (
    <div className="flex flex-col gap-0.5 sm:flex-row sm:gap-3">
      <dt className="w-32 shrink-0 text-muted-foreground">{label}</dt>
      <dd className="min-w-0 break-words">{children}</dd>
    </div>
  );
}

export function AdminUserPage() {
  const { id } = useParams<{ id: string }>();
  const user = useAdminUser(id);
  usePageMeta({ title: "Admin — user — excboards", noindex: true });

  if (user.isLoading)
    return (
      <div className="flex flex-1 items-center justify-center text-muted-foreground">
        <Spinner />
      </div>
    );
  if (isNotFoundError(user.error)) return <NotFound title="User not found" />;
  if (user.isError || !user.data)
    return (
      <p className="p-8 text-center text-sm text-destructive">
        {getErrorMessage(user.error, "Failed to load user.")}
      </p>
    );

  const u = user.data;
  return (
    <div className="mx-auto flex w-full max-w-5xl flex-col gap-6 px-4 py-8">
      <Button asChild variant="ghost" size="sm" className="w-fit">
        <Link to="/admin?tab=users">
          <ArrowLeftIcon />
          Users
        </Link>
      </Button>

      <div className="flex items-center gap-3">
        <Avatar className="size-12">
          {u.profilePictureUrl && <AvatarImage src={u.profilePictureUrl} />}
          <AvatarFallback>{u.username.slice(0, 2).toUpperCase()}</AvatarFallback>
        </Avatar>
        <div className="min-w-0 flex-1">
          <div className="flex flex-wrap items-center gap-1.5">
            <h1 className="truncate text-xl font-semibold">{u.username}</h1>
            <UserStatusBadges user={u} />
          </div>
          <Link to={profilePath(u.username)} className="text-sm text-muted-foreground hover:underline">
            Public profile
          </Link>
        </div>
        <UserActionsMenu user={u} />
      </div>

      <Card className="py-4">
        <CardContent className="px-4">
          <dl className="flex flex-col gap-2 text-sm">
            <Row label="Email">{u.email}</Row>
            <Row label="Joined">{formatDate(u.createdAtUtc)}</Row>
            <Row label="Boards">{u.boardCount}</Row>
            <Row label="Active sessions">{u.activeSessions}</Row>
            {u.isBanned && (
              <>
                <Row label="Banned">{formatDate(u.bannedAt)}</Row>
                <Row label="Ban ends">{u.bannedUntil ? formatDate(u.bannedUntil) : "Never (permanent)"}</Row>
                <Row label="Reason">{u.banReason || "—"}</Row>
              </>
            )}
          </dl>
        </CardContent>
      </Card>

      <section className="flex flex-col gap-3">
        <h2 className="font-medium">Boards</h2>
        <AdminBoardsTab ownerId={u.userId} />
      </section>

      <section className="flex flex-col gap-3">
        <h2 className="font-medium">Admin actions on this user</h2>
        <AdminAuditTab targetId={u.userId} />
      </section>
    </div>
  );
}
