import { useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { ArrowRightLeftIcon } from "lucide-react";
import { toast } from "sonner";
import { ConfirmDialog } from "@/components/ConfirmDialog";
import { Avatar, AvatarFallback, AvatarImage } from "@/components/ui/avatar";
import { Input } from "@/components/ui/input";
import { getErrorMessage } from "@/lib/api";
import { cn } from "@/lib/utils";
import { searchUsers, type UserSearchResult } from "@/features/search/api";
import { useTransferBoard } from "../queries";
import { useDebouncedValue } from "../utils";

export function TransferBoardDialog({
  boardId,
  boardName,
  currentOwnerId,
  open,
  onOpenChange,
}: {
  boardId: string;
  boardName: string;
  currentOwnerId: string;
  open: boolean;
  onOpenChange: (open: boolean) => void;
}) {
  const transfer = useTransferBoard();
  const [query, setQuery] = useState("");
  const [selected, setSelected] = useState<UserSearchResult | null>(null);
  const [error, setError] = useState<string | null>(null);
  const debounced = useDebouncedValue(query.trim());

  const results = useQuery({
    queryKey: ["admin", "transfer-search", debounced],
    queryFn: () => searchUsers(debounced, undefined, 6),
    enabled: open && debounced.length > 0,
  });
  const candidates = (results.data?.result ?? []).filter(
    (u) => u.userId.toLowerCase() !== currentOwnerId.toLowerCase()
  );

  function handleOpenChange(next: boolean) {
    if (next) {
      setQuery("");
      setSelected(null);
      setError(null);
    }
    onOpenChange(next);
  }

  async function confirm() {
    if (!selected) {
      setError("Pick the new owner.");
      throw new Error("validation");
    }
    try {
      await transfer.mutateAsync({ boardId, newOwnerId: selected.userId });
      toast.success(`Transferred to ${selected.username}`);
    } catch (err) {
      setError(getErrorMessage(err, "Couldn't transfer the board."));
      throw err;
    }
  }

  return (
    <ConfirmDialog
      open={open}
      onOpenChange={handleOpenChange}
      title={`Transfer "${boardName}"`}
      description="The new owner gets full control. The current owner loses access unless they're a collaborator."
      confirmLabel="Transfer"
      confirmVariant="default"
      icon={<ArrowRightLeftIcon />}
      onConfirm={confirm}
    >
      <div className="flex flex-col gap-2">
        <Input
          value={query}
          onChange={(e) => {
            setQuery(e.target.value);
            setError(null);
          }}
          placeholder="Search users…"
          aria-label="Search new owner"
        />
        <ul className="flex max-h-56 flex-col gap-1 overflow-y-auto" role="listbox">
          {candidates.map((u) => (
            <li key={u.userId}>
              <button
                type="button"
                role="option"
                aria-selected={selected?.userId === u.userId}
                onClick={() => setSelected(u)}
                className={cn(
                  "flex w-full items-center gap-2 rounded-md px-2 py-1.5 text-left text-sm hover:bg-accent",
                  selected?.userId === u.userId && "bg-accent"
                )}
              >
                <Avatar className="size-6">
                  {u.profilePictureUrl && <AvatarImage src={u.profilePictureUrl} />}
                  <AvatarFallback>{u.username.slice(0, 2).toUpperCase()}</AvatarFallback>
                </Avatar>
                {u.username}
              </button>
            </li>
          ))}
          {debounced && !results.isLoading && candidates.length === 0 && (
            <li className="px-2 py-1.5 text-sm text-muted-foreground">No users found.</li>
          )}
        </ul>
        {error && <p className="text-sm text-destructive">{error}</p>}
      </div>
    </ConfirmDialog>
  );
}
