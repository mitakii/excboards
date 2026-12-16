import { useState } from "react";
import { BanIcon } from "lucide-react";
import { toast } from "sonner";
import { ConfirmDialog } from "@/components/ConfirmDialog";
import { Field, FieldLabel } from "@/components/ui/field";
import { Textarea } from "@/components/ui/textarea";
import { getErrorMessage } from "@/lib/api";
import { useBanUser } from "../queries";
import { AdminSelect } from "./AdminToolbar";

const DURATIONS = [
  { value: "1", label: "1 day" },
  { value: "7", label: "7 days" },
  { value: "30", label: "30 days" },
  { value: "permanent", label: "Permanent" },
] as const;
type Duration = (typeof DURATIONS)[number]["value"];

const MAX_REASON = 500;

export function BanUserDialog({
  userId,
  username,
  open,
  onOpenChange,
}: {
  userId: string;
  username: string;
  open: boolean;
  onOpenChange: (open: boolean) => void;
}) {
  const ban = useBanUser();
  const [reason, setReason] = useState("");
  const [duration, setDuration] = useState<Duration>("7");
  const [error, setError] = useState<string | null>(null);

  function handleOpenChange(next: boolean) {
    if (next) {
      setReason("");
      setDuration("7");
      setError(null);
    }
    onOpenChange(next);
  }

  async function confirm() {
    if (!reason.trim()) {
      setError("A reason is required.");
      throw new Error("validation");
    }
    const until =
      duration === "permanent"
        ? null
        : new Date(Date.now() + Number(duration) * 86_400_000).toISOString();
    try {
      await ban.mutateAsync({ userId, reason: reason.trim(), until });
      toast.success(`${username} banned`);
    } catch (err) {
      setError(getErrorMessage(err, "Couldn't ban the user."));
      throw err;
    }
  }

  return (
    <ConfirmDialog
      open={open}
      onOpenChange={handleOpenChange}
      title={`Ban ${username}?`}
      description="They're signed out everywhere within seconds and can't sign in. Their boards are hidden from everyone but admins until you unban them."
      confirmLabel="Ban user"
      icon={<BanIcon />}
      onConfirm={confirm}
    >
      <div className="flex flex-col gap-3">
        <Field>
          <FieldLabel htmlFor="ban-reason">Reason (shown to the user)</FieldLabel>
          <Textarea
            id="ban-reason"
            value={reason}
            maxLength={MAX_REASON}
            onChange={(e) => {
              setReason(e.target.value);
              setError(null);
            }}
            placeholder="e.g. Spam boards"
          />
        </Field>
        <Field>
          <FieldLabel htmlFor="ban-duration">Duration</FieldLabel>
          <AdminSelect
            label="Ban duration"
            value={duration}
            onChange={setDuration}
            options={DURATIONS}
          />
        </Field>
        {error && <p className="text-sm text-destructive">{error}</p>}
      </div>
    </ConfirmDialog>
  );
}
