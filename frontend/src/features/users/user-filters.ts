import type { UserQuery } from "./users-api";
import { ACCOUNT_STATUS_FILTERS } from "./user-status";

// Bộ lọc danh sách tài khoản nằm trên URL (?q=&status=&role=&page=): quay lại / tải lại trang giữ nguyên bộ lọc
type Params = { get(name: string): string | null };

export function parseUserQuery(params: Params): UserQuery {
  const status = params.get("status");
  const page = Number(params.get("page"));
  return {
    search: params.get("q")?.trim() || undefined,
    status: ACCOUNT_STATUS_FILTERS.find((item) => item.value === status)?.value ?? "active",
    role: params.get("role")?.trim() || undefined,
    page: Number.isInteger(page) && page > 0 ? page : 1,
  };
}

// Đổi bộ lọc → về trang 1; chỉ đổi trang thì giữ bộ lọc. Giá trị mặc định không ghi lên URL.
export function usersHref(query: UserQuery, patch: Partial<UserQuery>): string {
  const next = { ...query, ...patch, page: patch.page ?? 1 };
  const params = new URLSearchParams();
  if (next.search) params.set("q", next.search);
  if (next.status !== "active") params.set("status", next.status);
  if (next.role) params.set("role", next.role);
  if (next.page > 1) params.set("page", String(next.page));
  const text = params.toString();
  return text ? `/admin/users?${text}` : "/admin/users";
}
