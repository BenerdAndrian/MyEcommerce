import "server-only";
import { cacheLife, cacheTag } from "next/cache";
import { backendFetch } from "@/lib/server/backend";
import {
  PRODUCT_SORTS,
  type Category,
  type PagedResult,
  type ProductImage,
  type ProductOption,
  type ProductQuery,
  type ProductSummary,
  type ProductVariant,
} from "./types";

// Đọc catalog công khai từ Server Component. ⚙️ `use cache` + cacheLife("minutes"): trang storefront dùng chung một bản
// (không phụ thuộc người xem), backend không bị gọi lại mỗi lượt xem; dữ liệu cũ tối đa vài phút.
// Không gửi token (auth: false) nên không có dữ liệu riêng của ai lọt vào cache; không gắn IP người xem (clientIp: false):
// bản cache dùng chung, và `use cache` không cho đọc headers() của request.

async function getJson<T>(path: string): Promise<T> {
  const response = await backendFetch(path, { auth: false, clientIp: false });
  if (!response.ok) throw new Error(`GET ${path} → HTTP ${response.status}`);
  return (await response.json()) as T;
}

// 404 → null (trang chi tiết hiện notFound), lỗi khác → ném
async function getJsonOrNull<T>(path: string): Promise<T | null> {
  const response = await backendFetch(path, { auth: false, clientIp: false });
  if (response.status === 404) return null;
  if (!response.ok) throw new Error(`GET ${path} → HTTP ${response.status}`);
  return (await response.json()) as T;
}

export function productSearchParams(query: ProductQuery): URLSearchParams {
  const params = new URLSearchParams({ IsActive: "true" });
  const sort = PRODUCT_SORTS[query.sort ?? "newest"];
  params.set("SortBy", sort.sortBy);
  if (sort.descending !== undefined) params.set("Descending", String(sort.descending));
  if (query.categoryId) params.set("CategoryId", String(query.categoryId));
  if (query.search?.trim()) params.set("Search", query.search.trim());
  if (query.inStock) params.set("InStock", "true");
  params.set("CurrentPage", String(Math.max(1, query.page ?? 1)));
  params.set("PageSize", String(Math.min(48, Math.max(1, query.pageSize ?? 12))));
  return params;
}

export async function getProducts(query: ProductQuery): Promise<PagedResult<ProductSummary>> {
  "use cache";
  cacheLife("minutes");
  cacheTag("products");
  return getJson(`/api/Product?${productSearchParams(query)}`);
}

export async function getCategories(): Promise<Category[]> {
  "use cache";
  cacheLife("hours");
  cacheTag("categories");
  return getJson("/api/Category");
}

export type ProductDetail = {
  product: ProductSummary;
  images: ProductImage[];
  variants: ProductVariant[];
  options: ProductOption[];
};

export async function getProductDetail(id: number): Promise<ProductDetail | null> {
  "use cache";
  cacheLife("minutes");
  cacheTag("products", `product-${id}`);
  const product = await getJsonOrNull<ProductSummary>(`/api/Product/${id}`);
  if (!product || !product.isActive) return null;
  const [images, variants, options] = await Promise.all([
    getJson<ProductImage[]>(`/api/ProductImage/${id}`),
    getJson<ProductVariant[]>(`/api/products/productVariant/${id}`),
    getJson<ProductOption[]>(`/api/ProductOption?productID=${id}`),
  ]);
  return {
    product,
    images: [...images].sort((a, b) => Number(b.isPrimary) - Number(a.isPrimary) || a.displayOrder - b.displayOrder),
    variants,
    options: [...options].sort((a, b) => a.sortOrder - b.sortOrder),
  };
}
