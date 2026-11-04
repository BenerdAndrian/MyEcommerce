import type { StatusMap } from "@/components/common/data-display";

// Trạng thái tài khoản suy ra từ các mốc thời gian backend trả (DeletedAt > LockedAt > DeletionRequestedAt).
// Bộ lọc dùng đúng giá trị `Status` của GET api/User (active | locked | deleted | pendingDeletion | all).
export type AccountStatus = "active" | "locked" | "deleted" | "pendingDeletion";

export const ACCOUNT_STATUS: StatusMap<AccountStatus> = {
  active: { label: "Đang dùng", tone: "success" },
  locked: { label: "Đã khóa", tone: "danger" },
  deleted: { label: "Đã đóng", tone: "neutral" },
  pendingDeletion: { label: "Chờ xóa", tone: "warning" },
};

export const ACCOUNT_STATUS_FILTERS: { value: AccountStatus | "all"; label: string }[] = [
  { value: "active", label: "Đang dùng" },
  { value: "locked", label: "Đã khóa" },
  { value: "pendingDeletion", label: "Chờ xóa" },
  { value: "deleted", label: "Đã đóng" },
  { value: "all", label: "Tất cả" },
];

export function accountStatus(user: {
  deletedAt: string | null;
  lockedAt: string | null;
  deletionRequestedAt: string | null;
}): AccountStatus {
  if (user.deletedAt) return "deleted";
  if (user.lockedAt) return "locked";
  if (user.deletionRequestedAt) return "pendingDeletion";
  return "active";
}

// Vai trò chính không gỡ được ở danh sách vai trò bổ sung (backend từ chối); các vai trò còn lại gỡ được
export function removableRoles(roles: readonly string[], primaryRole: string): string[] {
  return roles.filter((role) => role.toLowerCase() !== primaryRole.toLowerCase());
}

// Vai trò còn thêm được = mọi vai trò của hệ thống trừ vai trò đã có
export function addableRoles(allRoles: readonly string[], current: readonly string[]): string[] {
  const held = new Set(current.map((role) => role.toLowerCase()));
  return allRoles.filter((role) => !held.has(role.toLowerCase()));
}
