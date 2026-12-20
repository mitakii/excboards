import { Link } from "react-router-dom";
import { UserCheckIcon, UserPlusIcon } from "lucide-react";
import { toast } from "sonner";
import { Button } from "@/components/ui/button";
import { getErrorMessage } from "@/lib/api";
import { useToggleFollow } from "../queries";

/** isFollowing === null means the viewer is anonymous: offer a login link instead. */
export function FollowButton({
  userId,
  isFollowing,
}: {
  userId: string;
  isFollowing: boolean | null;
}) {
  const toggle = useToggleFollow();

  if (isFollowing == null) {
    return (
      <Button asChild size="sm" className="shrink-0">
        <Link to="/login">
          <UserPlusIcon />
          Follow
        </Link>
      </Button>
    );
  }

  return (
    <Button
      type="button"
      size="sm"
      variant={isFollowing ? "outline" : "default"}
      aria-pressed={isFollowing}
      className="shrink-0"
      onClick={() =>
        toggle(userId, !isFollowing, (err) =>
          toast.error(getErrorMessage(err, "Couldn't update follow."))
        )
      }
    >
      {isFollowing ? <UserCheckIcon /> : <UserPlusIcon />}
      {isFollowing ? "Following" : "Follow"}
    </Button>
  );
}
