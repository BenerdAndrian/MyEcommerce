import { PRODUCT_SORTS, type ProductQuery, type ProductSortKey } from "./types";

// Bộ lọc của trang /products nằm trên URL (?category=&search=&sort=&inStock=&page=): chia sẻ / lưu link được,
// nút Back hoạt động, máy tìm kiếm đọc được. Một chỗ đọc URL → ProductQuery và một chỗ tạo URL từ ProductQuery.

export const PRODUCTS_PAGE_SIZE = 12;

type RawParams = Record<string, string | string[] | undefined>;

function first(value: string | string[] | undefined): string | undefined {
  return Array.isArray(value) ? value[0] : value;
}

function positiveInt(value: string | undefined): number | undefined {
  const parsed = Number(value);
  return Number.isInteger(parsed) && parsed > 0 ? parsed : undefined;
}

export function parseProductQuery(params: RawParams): ProductQuery {
  const sort = first(params.sort);
  return {
    categoryId: positiveInt(first(params.category)),
    search: first(params.search)?.trim().slice(0, 100) || undefined,
    sort: sort && sort in PRODUCT_SORTS ? (sort as ProductSortKey) : "newest",
    inStock: first(params.inStock) === "1",
    page: positiveInt(first(params.page)) ?? 1,
    pageSize: PRODUCTS_PAGE_SIZE,
  };
}

// Đổi một phần bộ lọc → URL mới. Đổi bộ lọc (không phải trang) thì quay về trang 1.
export function productsHref(query: ProductQuery, patch: Partial<ProductQuery> = {}): string {
  const next = { ...query, ...patch };
  if (!("page" in patch)) next.page = 1;
  const params = new URLSearchParams();
  if (next.categoryId) params.set("category", String(next.categoryId));
  if (next.search) params.set("search", next.search);
  if (next.sort && next.sort !== "newest") params.set("sort", next.sort);
  if (next.inStock) params.set("inStock", "1");
  if (next.page && next.page > 1) params.set("page", String(next.page));
  const search = params.toString();
  return search ? `/products?${search}` : "/products";
}
