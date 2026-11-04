import { tabStatuses, type AdminAfterSaleTab } from "./after-sale-admin-rules";

// Bộ lọc danh sách đổi / trả quản trị trên URL (?tab=&type=&q=&page=). Giá trị lạ bị bỏ; tab mặc định "Chờ duyệt".
export type AdminAfterSaleFilters = {
  tab: AdminAfterSaleTab;
  type?: 0 | 1;
  search?: string;
  page: number;
};

type Params = { get(name: string): string | null };

export function parseAdminAfterSaleFilters(params: Params): AdminAfterSaleFilters {
  const page = Number(params.get("page"));
  const type = params.get("type");
  return {
    tab: tabStatuses(params.get("tab")).key,
    type: type === "0" ? 0 : type === "1" ? 1 : undefined,
    search: params.get("q")?.trim() || undefined,
    page: Number.isInteger(page) && page > 0 ? page : 1,
  };
}

// Đổi bộ lọc → về trang 1; tab mặc định và giá trị trống không ghi lên URL
export function adminAfterSalesHref(current: AdminAfterSaleFilters, patch: Partial<AdminAfterSaleFilters>): string {
  const next = { ...current, ...patch, page: patch.page ?? 1 };
  const params = new URLSearchParams();
  if (next.tab !== "pending") params.set("tab", next.tab);
  if (next.type !== undefined) params.set("type", String(next.type));
  if (next.search) params.set("q", next.search);
  if (next.page > 1) params.set("page", String(next.page));
  const text = params.toString();
  return text ? `/admin/after-sales?${text}` : "/admin/after-sales";
}
