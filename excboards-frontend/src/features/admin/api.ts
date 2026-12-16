import { api, type CursorEnvelope } from "@/lib/api";

export const ADMIN_API = "/api/admin";

export type AdminUserFilter = "All" | "Banned" | "Admins";
export type AdminBoardFilter =
  | "All"
  | "Published"
  | "Private"
  | "Deleted"
  | "BannedOwner";

export const ADMIN_ACTIONS = [
  "BanUser",
  "UnbanUser",
  "ForceLogout",
  "GrantAdmin",
  "RevokeAdmin",
  "EditBoardOverview",
  "EditBoardScene",
  "PublishBoard",
  "UnpublishBoard",
  "DeleteBoard",
  "RestoreBoard",
  "TransferBoard",
  "AddCollaborator",
  "UpdateCollaborator",
  "RemoveCollaborator",
] as const;
export type AdminAction = (typeof ADMIN_ACTIONS)[number];

/** Mirrors backend Application.Dto.AdminStatsDto. */
export interface AdminStats {
  totalUsers: number;
  bannedUsers: number;
  admins: number;
  newUsers7d: number;
  newUsers30d: number;
  totalBoards: number;
  publishedBoards: number;
  deletedBoardsPendingPurge: number;
  newBoards7d: number;
  newBoards30d: number;
  activeSessions: number;
}

/** Mirrors backend Application.Dto.AdminUserDto. */
export interface AdminUser {
  userId: string;
  username: string;
  email: string;
  profilePictureUrl: string;
  createdAtUtc: string;
  isAdmin: boolean;
  /** Only true while the ban is active. */
  isBanned: boolean;
  bannedAt: string | null;
  bannedUntil: string | null;
  banReason: string | null;
  boardCount: number;
}

export interface AdminUserDetail extends AdminUser {
  bannedById: string | null;
  activeSessions: number;
}

/** Mirrors backend Domain.Dto.AdminBoardDto. */
export interface AdminBoard {
  id: string;
  name: string;
  description: string | null;
  ownerId: string;
  ownerUsername: string;
  ownerBanned: boolean;
  isPublished: boolean;
  created: string;
  updated: string;
  deletedAt: string | null;
  collaboratorCount: number;
  likesCount: number;
}

/** Mirrors backend Domain.Dto.AdminAuditEntryDto. */
export interface AdminAuditEntry {
  id: string;
  adminId: string;
  adminUsername: string;
  action: AdminAction;
  targetType: "User" | "Board";
  targetId: string;
  targetName: string | null;
  reason: string | null;
  details: string | null;
  createdAt: string;
}

export async function getStats() {
  return (await api.get<AdminStats>(`${ADMIN_API}/stats`)).data;
}

export async function listUsers(
  params: { query?: string; filter: AdminUserFilter },
  cursor?: string,
  pageSize = 25
) {
  const res = await api.get<CursorEnvelope<AdminUser>>(`${ADMIN_API}/users`, {
    params: { ...params, query: params.query || undefined, cursor, pageSize },
  });
  return res.data;
}

export async function getUser(userId: string) {
  return (await api.get<AdminUserDetail>(`${ADMIN_API}/users/${userId}`)).data;
}

export async function banUser(
  userId: string,
  reason: string,
  until: string | null
) {
  await api.post(`${ADMIN_API}/users/${userId}/ban`, { reason, until });
}

export async function unbanUser(userId: string) {
  await api.post(`${ADMIN_API}/users/${userId}/unban`);
}

export async function forceLogout(userId: string) {
  await api.post(`${ADMIN_API}/users/${userId}/logout`);
}

export async function setAdminRole(userId: string, grant: boolean) {
  if (grant) await api.post(`${ADMIN_API}/users/${userId}/admin`);
  else await api.delete(`${ADMIN_API}/users/${userId}/admin`);
}

export async function listBoards(
  params: { query?: string; ownerId?: string; filter: AdminBoardFilter },
  cursor?: string,
  pageSize = 25
) {
  const res = await api.get<CursorEnvelope<AdminBoard>>(
    `${ADMIN_API}/boards`,
    {
      params: {
        ...params,
        query: params.query || undefined,
        cursor,
        pageSize,
      },
    }
  );
  return res.data;
}

export async function setBoardPublished(boardId: string, published: boolean) {
  await api.patch(
    `${ADMIN_API}/boards/${boardId}/${published ? "publish" : "unpublish"}`
  );
}

export async function deleteBoard(boardId: string, reason?: string) {
  await api.delete(`${ADMIN_API}/boards/${boardId}`, {
    params: { reason: reason || undefined },
  });
}

export async function restoreBoard(boardId: string) {
  await api.post(`${ADMIN_API}/boards/${boardId}/restore`);
}

export async function transferBoard(boardId: string, newOwnerId: string) {
  await api.post(`${ADMIN_API}/boards/${boardId}/transfer`, { newOwnerId });
}

export async function listAudit(
  params: { action?: AdminAction; adminId?: string; targetId?: string },
  cursor?: string,
  pageSize = 30
) {
  const res = await api.get<CursorEnvelope<AdminAuditEntry>>(
    `${ADMIN_API}/audit`,
    { params: { ...params, cursor, pageSize } }
  );
  return res.data;
}
