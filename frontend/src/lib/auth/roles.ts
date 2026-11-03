// Vai trò được vào khu quản trị. Backend vẫn kiểm quyền từng endpoint; ở đây chỉ quyết định hiện giao diện nào.
export const STAFF_ROLES = ["Admin", "Warehouse", "Accountant"] as const;

export function isStaff(roles: readonly string[]): boolean {
  return roles.some((role) => (STAFF_ROLES as readonly string[]).includes(role));
}

export function hasRole(roles: readonly string[], ...wanted: string[]): boolean {
  return roles.some((role) => wanted.includes(role));
}
