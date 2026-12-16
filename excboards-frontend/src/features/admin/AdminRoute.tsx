import { Navigate, Outlet, useLocation } from "react-router-dom";
import { RouteNotFound } from "@/components/NotFound";
import { Spinner } from "@/components/ui/spinner";
import { useStatus } from "@/features/auth/queries";

/** Site admins only. Others get a plain 404 so the panel's existence isn't advertised;
 * the API enforces the same rule on every /api/admin call. */
export function AdminRoute() {
  const { data: user, isLoading } = useStatus();
  const location = useLocation();

  if (isLoading) {
    return (
      <div className="flex flex-1 items-center justify-center text-muted-foreground">
        <Spinner />
      </div>
    );
  }

  if (!user) return <Navigate to="/login" state={{ from: location }} replace />;
  if (!user.isAdmin) return <RouteNotFound />;

  return <Outlet />;
}
