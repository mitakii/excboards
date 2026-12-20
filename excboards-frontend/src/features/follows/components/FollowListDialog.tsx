import { Link } from "react-router-dom";
import { LoadMore } from "@/components/LoadMore";
import { Avatar, AvatarFallback, AvatarImage } from "@/components/ui/avatar";
import {
  Dialog,
  DialogContent,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { Spinner } from "@/components/ui/spinner";
import { getErrorMessage } from "@/lib/api";
import { flattenCursorPages } from "@/lib/cursorPaging";
import { profilePath } from "@/lib/routes";
import { useFollowUsers } from "../queries";

export type FollowListKind = "followers" | "following";

export function FollowListDialog({
  userId,
  kind,
  onOpenChange,
}: {
  userId: string;
  kind: FollowListKind | null;
  onOpenChange: (open: boolean) => void;
}) {
  return (
    <Dialog open={kind !== null} onOpenChange={onOpenChange}>
      <DialogContent className="max-h-[80vh] overflow-y-auto sm:max-w-sm">
        <DialogHeader>
          <DialogTitle>{kind === "following" ? "Following" : "Followers"}</DialogTitle>
        </DialogHeader>
        {kind && <FollowList key={kind} userId={userId} kind={kind} onNavigate={() => onOpenChange(false)} />}
      </DialogContent>
    </Dialog>
  );
}

function FollowList({
  userId,
  kind,
  onNavigate,
}: {
  userId: string;
  kind: FollowListKind;
  onNavigate: () => void;
}) {
  const list = useFollowUsers(userId, kind, true);
  const { items } = flattenCursorPages(list.data, (u) => u.userId);

  if (list.isLoading) {
    return (
      <div className="flex justify-center py-6 text-muted-foreground">
        <Spinner />
      </div>
    );
  }

  if (list.isError) {
    return (
      <p className="text-sm text-destructive">
        {getErrorMessage(list.error, "Failed to load users.")}
      </p>
    );
  }

  if (items.length === 0) {
    return (
      <p className="py-4 text-center text-sm text-muted-foreground">
        {kind === "following" ? "Not following anyone yet." : "No followers yet."}
      </p>
    );
  }

  return (
    <div className="space-y-1">
      <ul className="space-y-1">
        {items.map((user) => (
          <li key={user.userId}>
            <Link
              to={profilePath(user.username)}
              onClick={onNavigate}
              className="flex items-center gap-3 rounded-md px-2 py-1.5 hover:bg-accent"
            >
              <Avatar size="sm">
                {user.profilePictureUrl && <AvatarImage src={user.profilePictureUrl} />}
                <AvatarFallback>{user.username.slice(0, 2).toUpperCase()}</AvatarFallback>
              </Avatar>
              <span className="truncate text-sm text-foreground">{user.username}</span>
            </Link>
          </li>
        ))}
      </ul>
      <LoadMore
        shown={items.length}
        total={undefined}
        hasMore={!!list.hasNextPage}
        loading={list.isFetchingNextPage}
        onLoadMore={() => list.fetchNextPage()}
        pagesLoaded={list.data?.pages.length}
      />
    </div>
  );
}
