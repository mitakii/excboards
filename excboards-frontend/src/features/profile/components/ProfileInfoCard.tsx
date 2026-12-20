import { useState } from "react";
import { Link } from "react-router-dom";
import { SettingsIcon } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Card, CardContent } from "@/components/ui/card";
import { Avatar, AvatarFallback, AvatarImage } from "@/components/ui/avatar";
import { useUserBoardStats } from "@/features/boards/queries";
import { FollowButton } from "@/features/follows/components/FollowButton";
import {
  FollowListDialog,
  type FollowListKind,
} from "@/features/follows/components/FollowListDialog";
import { useFollowStats } from "@/features/follows/queries";
import type { UserProfile } from "../api";

function plural(count: number, one: string, many: string) {
  return `${count} ${count === 1 ? one : many}`;
}

export function ProfileInfoCard({
  profile,
  isOwnProfile = false,
}: {
  profile: UserProfile;
  isOwnProfile?: boolean;
}) {
  const joined = new Date(profile.createdAtUtc).toLocaleDateString(undefined, {
    year: "numeric",
    month: "long",
  });
  const stats = useUserBoardStats(profile.userId);
  const follows = useFollowStats(profile.userId);
  const [openList, setOpenList] = useState<FollowListKind | null>(null);

  return (
    <Card>
      <CardContent className="flex items-center gap-4">
        <Avatar size="lg" className="size-16 shrink-0">
          {profile.profilePictureUrl && <AvatarImage src={profile.profilePictureUrl} />}
          <AvatarFallback className="text-xl">
            {profile.username.slice(0, 2).toUpperCase()}
          </AvatarFallback>
        </Avatar>
        <div className="min-w-0 flex-1">
          <h1 className="truncate text-lg font-semibold text-foreground">{profile.username}</h1>
          <p className="text-sm text-muted-foreground">Joined {joined}</p>
          {follows.data && (
            <p className="mt-1 flex gap-3 text-xs text-muted-foreground tabular-nums">
              <button
                type="button"
                className="hover:text-foreground hover:underline"
                onClick={() => setOpenList("followers")}
              >
                <span className="font-medium text-foreground">{follows.data.followerCount}</span>{" "}
                {follows.data.followerCount === 1 ? "follower" : "followers"}
              </button>
              <button
                type="button"
                className="hover:text-foreground hover:underline"
                onClick={() => setOpenList("following")}
              >
                <span className="font-medium text-foreground">{follows.data.followingCount}</span>{" "}
                following
              </button>
            </p>
          )}
          {stats.data && (
            <p className="mt-1 text-xs text-muted-foreground tabular-nums">
              {plural(stats.data.publicBoards, "public board", "public boards")}
              {" · "}
              {plural(stats.data.likesReceived, "like", "likes")}
              {" · "}
              contributed to {plural(stats.data.contributedBoards, "board", "boards")}
            </p>
          )}
        </div>
        {!isOwnProfile && follows.data && (
          <FollowButton userId={profile.userId} isFollowing={follows.data.isFollowing} />
        )}
        {isOwnProfile && (
          <Button asChild variant="outline" size="sm" className="shrink-0">
            <Link to="/settings">
              <SettingsIcon />
              Settings
            </Link>
          </Button>
        )}
      </CardContent>
      <FollowListDialog
        userId={profile.userId}
        kind={openList}
        onOpenChange={(open) => !open && setOpenList(null)}
      />
    </Card>
  );
}
