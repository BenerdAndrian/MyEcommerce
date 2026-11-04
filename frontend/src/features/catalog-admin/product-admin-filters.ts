import type { AdminProductQuery } from "./product-admin-api";

// Bộ lọc danh sách sản phẩm quản trị trên URL (?q=&category=&brand=&status=&page=)
type Params = { get(name: string): string | null };

const positive = (value: string | null) => {
  const number = Number(value);
  return Number.isInteger(number) && number > 0 ? number : undefined;
};

const STATUSES = ["all", "active", "inactive"] as const;

export function parseAdminProductQuery(params: Params): AdminProductQuery {
  const status = params.get("status");
  return {
    search: params.get("q")?.trim() || undefined,
    categoryId: positive(params.get("category")),
    brandId: positive(params.get("brand")),
    status: STATUSES.find((item) => item === status) ?? "all",
    page: positive(params.get("page")) ?? 1,
  };
}

// Đổi bộ lọc → về trang 1; giá trị mặc định không ghi lên URL
export function adminProductsHref(query: AdminProductQuery, patch: Partial<AdminProductQuery>): string {
  const next = { ...query, ...patch, page: patch.page ?? 1 };
  const params = new URLSearchParams();
  if (next.search) params.set("q", next.search);
  if (next.categoryId) params.set("category", String(next.categoryId));
  if (next.brandId) params.set("brand", String(next.brandId));
  if (next.status !== "all") params.set("status", next.status);
  if (next.page > 1) params.set("page", String(next.page));
  const text = params.toString();
  return text ? `/admin/products?${text}` : "/admin/products";
}
