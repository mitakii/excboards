import { useState } from "react";
import { Link } from "react-router-dom";
import { useQueryClient } from "@tanstack/react-query";
import {
  ArrowRightLeftIcon,
  ExternalLinkIcon,
  EyeIcon,
  EyeOffIcon,
  InfoIcon,
  MoreHorizontalIcon,
  Trash2Icon,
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
import { Input } from "@/components/ui/input";
import { getErrorMessage } from "@/lib/api";
import { BoardOverviewDialog } from "@/features/boards/components/BoardOverviewDialog";
import type { AdminBoard } from "../api";
import { useAdminDeleteBoard, useRestoreBoard, useSetBoardPublished } from "../queries";
import { TransferBoardDialog } from "./TransferBoardDialog";

type Pending = "overview" | "publish" | "unpublish" | "delete" | "restore" | "transfer" | null;

export function BoardActionsMenu({ board }: { board: AdminBoard }) {
  const queryClient = useQueryClient();
  const [pending, setPending] = useState<Pending>(null);
  const [deleteReason, setDeleteReason] = useState("");
  const deleted = board.deletedAt !== null;

  const setPublished = useSetBoardPublished();
  const remove = useAdminDeleteBoard();
  const restore = useRestoreBoard();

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
          <Button variant="ghost" size="icon" aria-label={`Actions for ${board.name}`}>
            <MoreHorizontalIcon />
          </Button>
        </DropdownMenuTrigger>
        <DropdownMenuContent align="end">
          {deleted ? (
            <DropdownMenuItem onSelect={() => setPending("restore")}>
              <UndoIcon />
              Restore
            </DropdownMenuItem>
          ) : (
            <>
              <DropdownMenuItem asChild>
                <Link to={`/boards/${board.id}`}>
                  <ExternalLinkIcon />
                  Open canvas
                </Link>
              </DropdownMenuItem>
              <DropdownMenuItem onSelect={() => setPending("overview")}>
                <InfoIcon />
                Edit overview…
              </DropdownMenuItem>
              {board.isPublished ? (
                <DropdownMenuItem onSelect={() => setPending("unpublish")}>
                  <EyeOffIcon />
                  Unpublish
                </DropdownMenuItem>
              ) : (
                <DropdownMenuItem onSelect={() => setPending("publish")}>
                  <EyeIcon />
                  Publish
                </DropdownMenuItem>
              )}
              <DropdownMenuItem onSelect={() => setPending("transfer")}>
                <ArrowRightLeftIcon />
                Transfer ownership…
              </DropdownMenuItem>
              <DropdownMenuSeparator />
              <DropdownMenuItem
                variant="destructive"
                onSelect={() => {
                  setDeleteReason("");
                  setPending("delete");
                }}
              >
                <Trash2Icon />
                Delete…
              </DropdownMenuItem>
            </>
          )}
        </DropdownMenuContent>
      </DropdownMenu>

      {pending === "overview" && (
        <BoardOverviewDialog
          boardId={board.id}
          open
          onOpenChange={(open) => {
            if (open) return;
            setPending(null);
            // overview edits invalidate ["boards", id]; the admin list needs a refresh too
            queryClient.invalidateQueries({ queryKey: ["admin", "boards"] });
          }}
        />
      )}
      <TransferBoardDialog
        boardId={board.id}
        boardName={board.name}
        currentOwnerId={board.ownerId}
        open={pending === "transfer"}
        onOpenChange={close}
      />
      <ConfirmDialog
        open={pending === "publish"}
        onOpenChange={close}
        title={`Publish "${board.name}"?`}
        description="Anyone can view it, and it shows up in latest and search."
        confirmLabel="Publish"
        confirmVariant="default"
        onConfirm={run(
          () => setPublished.mutateAsync({ boardId: board.id, published: true }),
          "Board published",
          "Couldn't publish."
        )}
      />
      <ConfirmDialog
        open={pending === "unpublish"}
        onOpenChange={close}
        title={`Unpublish "${board.name}"?`}
        description="Only the owner and collaborators will be able to see it."
        confirmLabel="Unpublish"
        onConfirm={run(
          () => setPublished.mutateAsync({ boardId: board.id, published: false }),
          "Board unpublished",
          "Couldn't unpublish."
        )}
      />
      <ConfirmDialog
        open={pending === "delete"}
        onOpenChange={close}
        title={`Delete "${board.name}"?`}
        description="It disappears immediately. You can restore it until the cleanup job purges it after the grace period."
        confirmLabel="Delete"
        icon={<Trash2Icon />}
        onConfirm={run(
          () => remove.mutateAsync({ boardId: board.id, reason: deleteReason.trim() }),
          "Board deleted",
          "Couldn't delete."
        )}
      >
        <Input
          value={deleteReason}
          onChange={(e) => setDeleteReason(e.target.value)}
          maxLength={500}
          placeholder="Reason (optional, kept in the audit log)"
          aria-label="Delete reason"
        />
      </ConfirmDialog>
      <ConfirmDialog
        open={pending === "restore"}
        onOpenChange={close}
        title={`Restore "${board.name}"?`}
        confirmLabel="Restore"
        confirmVariant="default"
        onConfirm={run(() => restore.mutateAsync(board.id), "Board restored", "Couldn't restore.")}
      />
    </>
  );
}
