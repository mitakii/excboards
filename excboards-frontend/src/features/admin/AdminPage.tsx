import { useSearchParams } from "react-router-dom";
import { HistoryIcon, LayoutDashboardIcon, LayoutGridIcon, UsersIcon } from "lucide-react";
import { Tabs, TabsContent, TabsList, TabsTrigger } from "@/components/ui/tabs";
import { usePageMeta } from "@/lib/usePageMeta";
import { AdminAuditTab } from "./components/AdminAuditTab";
import { AdminBoardsTab } from "./components/AdminBoardsTab";
import { AdminDashboard } from "./components/AdminDashboard";
import { AdminUsersTab } from "./components/AdminUsersTab";

const TABS = ["dashboard", "users", "boards", "audit"] as const;
type AdminTab = (typeof TABS)[number];

export function AdminPage() {
  usePageMeta({ title: "Admin — excboards", noindex: true });
  const [searchParams, setSearchParams] = useSearchParams();
  const requested = searchParams.get("tab") as AdminTab | null;
  const tab: AdminTab = requested && TABS.includes(requested) ? requested : "dashboard";

  const changeTab = (value: string) =>
    setSearchParams(
      (params) => {
        if (value === "dashboard") params.delete("tab");
        else params.set("tab", value);
        return params;
      },
      { replace: true }
    );

  return (
    <div className="mx-auto flex w-full max-w-5xl flex-col gap-6 px-4 py-8">
      <h1 className="text-xl font-semibold text-foreground">Admin</h1>
      <Tabs value={tab} onValueChange={changeTab}>
        <TabsList aria-label="Admin sections">
          <TabsTrigger value="dashboard">
            <LayoutDashboardIcon />
            Dashboard
          </TabsTrigger>
          <TabsTrigger value="users">
            <UsersIcon />
            Users
          </TabsTrigger>
          <TabsTrigger value="boards">
            <LayoutGridIcon />
            Boards
          </TabsTrigger>
          <TabsTrigger value="audit">
            <HistoryIcon />
            Audit log
          </TabsTrigger>
        </TabsList>
        <TabsContent value="dashboard" className="pt-4">
          <AdminDashboard />
        </TabsContent>
        <TabsContent value="users" className="pt-4">
          <AdminUsersTab />
        </TabsContent>
        <TabsContent value="boards" className="pt-4">
          <AdminBoardsTab />
        </TabsContent>
        <TabsContent value="audit" className="pt-4">
          <AdminAuditTab />
        </TabsContent>
      </Tabs>
    </div>
  );
}
