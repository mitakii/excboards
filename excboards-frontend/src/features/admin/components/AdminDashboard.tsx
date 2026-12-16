import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card";
import { getErrorMessage } from "@/lib/api";
import { useAdminStats } from "../queries";

function Stat({ label, value, hint }: { label: string; value: number; hint?: string }) {
  return (
    <Card className="gap-1 py-4">
      <CardHeader className="px-4">
        <CardDescription>{label}</CardDescription>
        <CardTitle className="text-2xl tabular-nums">{value.toLocaleString()}</CardTitle>
      </CardHeader>
      {hint && (
        <CardContent className="px-4 text-xs text-muted-foreground">{hint}</CardContent>
      )}
    </Card>
  );
}

export function AdminDashboard() {
  const stats = useAdminStats();

  if (stats.isLoading)
    return <p className="py-8 text-center text-sm text-muted-foreground">Loading…</p>;
  if (stats.isError || !stats.data)
    return (
      <p className="py-8 text-center text-sm text-destructive">
        {getErrorMessage(stats.error, "Failed to load stats.")}
      </p>
    );

  const s = stats.data;
  return (
    <div className="flex flex-col gap-6">
      <section className="flex flex-col gap-2">
        <h2 className="text-sm font-medium text-muted-foreground">Users</h2>
        <div className="grid grid-cols-2 gap-3 md:grid-cols-4">
          <Stat label="Total users" value={s.totalUsers} />
          <Stat label="New (7 days)" value={s.newUsers7d} hint={`${s.newUsers30d} in 30 days`} />
          <Stat label="Banned" value={s.bannedUsers} />
          <Stat label="Active sessions" value={s.activeSessions} hint={`${s.admins} admins`} />
        </div>
      </section>
      <section className="flex flex-col gap-2">
        <h2 className="text-sm font-medium text-muted-foreground">Boards</h2>
        <div className="grid grid-cols-2 gap-3 md:grid-cols-4">
          <Stat label="Total boards" value={s.totalBoards} />
          <Stat label="Published" value={s.publishedBoards} />
          <Stat label="New (7 days)" value={s.newBoards7d} hint={`${s.newBoards30d} in 30 days`} />
          <Stat label="Deleted, awaiting purge" value={s.deletedBoardsPendingPurge} hint="Restorable" />
        </div>
      </section>
    </div>
  );
}
