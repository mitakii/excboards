import { useState } from "react";
import {
  BanIcon,
  LogOutIcon,
  MoreHorizontalIcon,
  ShieldCheckIcon,
  ShieldOffIcon,
  UndoIcon,
} from "lucide-react";
import { toast } from "sonner";
import { ConfirmDialog } from "@/components/ConfirmDialog";
import { Button } from "@/components/ui/button";
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuSeparator,
  DropdownMenuTrigger,
} from "@/components/ui/dropdown-menu";
import { getErrorMessage } from "@/lib/api";
import { useStatus } from "@/features/auth/queries";
import type { AdminUser } from "../api";
import { useForceLogout, useSetAdminRole, useUnbanUser } from "../queries";
import { BanUserDialog } from "./BanUserDialog";

type Pending = "ban" | "unban" | "logout" | "grant" | "revoke" | null;

export function UserActionsMenu({ user }: { user: AdminUser }) {
  const { data: me } = useStatus();
  const isSelf = me?.userId.toLowerCase() === user.userId.toLowerCase();
  const [pending, setPending] = useState<Pending>(null);

  const unban = useUnbanUser();
  const logout = useForceLogout();
  const setRole = useSetAdminRole();

  const run = (action: () => Promise<void>, success: string, failure: string) => async () => {
    try {
      await action();
      toast.success(success);
    } catch (err) {
      toast.error(getErrorMessage(err, failure));
      throw err;
    }
  };

  const close = (open: boolean) => !open && setPending(null);

  return (
    <>
      <DropdownMenu>
        <DropdownMenuTrigger asChild>
          <Button variant="ghost" size="icon" aria-label={`Actions for ${user.username}`}>
            <MoreHorizontalIcon />
          </Button>
        </DropdownMenuTrigger>
        <DropdownMenuContent align="end">
          {user.isBanned ? (
            <DropdownMenuItem onSelect={() => setPending("unban")}>
              <UndoIcon />
              Unban
            </DropdownMenuItem>
          ) : (
            <DropdownMenuItem
              variant="destructive"
              disabled={isSelf || user.isAdmin}
              onSelect={() => setPending("ban")}
            >
              <BanIcon />
              Ban…
            </DropdownMenuItem>
          )}
          <DropdownMenuItem onSelect={() => setPending("logout")}>
            <LogOutIcon />
            Sign out everywhere
          </DropdownMenuItem>
          <DropdownMenuSeparator />
          {user.isAdmin ? (
            <DropdownMenuItem disabled={isSelf} onSelect={() => setPending("revoke")}>
              <ShieldOffIcon />
              Revoke admin
            </DropdownMenuItem>
          ) : (
            <DropdownMenuItem disabled={user.isBanned} onSelect={() => setPending("grant")}>
              <ShieldCheckIcon />
              Make admin
            </DropdownMenuItem>
          )}
        </DropdownMenuContent>
      </DropdownMenu>

      <BanUserDialog
        userId={user.userId}
        username={user.username}
        open={pending === "ban"}
        onOpenChange={close}
      />
      <ConfirmDialog
        open={pending === "unban"}
        onOpenChange={close}
        title={`Unban ${user.username}?`}
        description="They can sign in again and their boards become visible."
        confirmLabel="Unban"
        confirmVariant="default"
        onConfirm={run(() => unban.mutateAsync(user.userId), "User unbanned", "Couldn't unban.")}
      />
      <ConfirmDialog
        open={pending === "logout"}
        onOpenChange={close}
        title={`Sign ${user.username} out everywhere?`}
        description="All their sessions end within the access-token lifetime (up to 15 minutes). They can sign in again."
        confirmLabel="Sign out"
        onConfirm={run(() => logout.mutateAsync(user.userId), "Sessions revoked", "Couldn't revoke sessions.")}
      />
      <ConfirmDialog
        open={pending === "grant"}
        onOpenChange={close}
        title={`Make ${user.username} an admin?`}
        description="Admins can edit every board, ban users and manage other admins."
        confirmLabel="Make admin"
        confirmVariant="default"
        onConfirm={run(
          () => setRole.mutateAsync({ userId: user.userId, grant: true }),
          "Admin role granted",
          "Couldn't grant the role."
        )}
      />
      <ConfirmDialog
        open={pending === "revoke"}
        onOpenChange={close}
        title={`Revoke admin from ${user.username}?`}
        confirmLabel="Revoke"
        onConfirm={run(
          () => setRole.mutateAsync({ userId: user.userId, grant: false }),
          "Admin role revoked",
          "Couldn't revoke the role."
        )}
      />
    </>
  );
}
