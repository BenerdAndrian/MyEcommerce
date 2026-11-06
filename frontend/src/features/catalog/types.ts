// Dữ liệu catalog đúng như backend trả về (GET /api/Product, /api/Category, …).
// Các endpoint này trả IActionResult nên OpenAPI chưa có kiểu → khai báo tay ở đây, một chỗ.

export type ProductSummary = {
  productID: number;
  productName: string;
  primaryImageUrl: string | null;
  minPrice: number;
  maxPrice: number;
  categoryID: number;
  brandId: number | null;
  description: string | null;
  soldQuantity: number;
  onStock: boolean;
  isActive: boolean;
  defaultVariantId: number | null;
};

export type PagedResult<T> = {
  items: T[];
  totalItems: number;
  totalPages: number;
  currentPage: number;
  pageSize: number;
};

export type Category = {
  categoryID: number;
  categoryName: string;
  imageUrl: string | null;
  categoryDescription: string | null;
};

export type ProductImage = {
  productImageId: number;
  productVariantId: number | null;
  url: string;
  isPrimary: boolean;
  displayOrder: number;
};

export type ProductVariant = {
  productVariantID: number;
  productID: number;
  sku: string;
  price: number;
  soldQuantity: number;
  optionValues: number[];
  // Mua online được theo cách nào (backend VariantPurchaseAvailability): còn hàng ở kho giao hàng / ở cửa hàng nhận đơn
  onStock: boolean;
  deliveryAvailable: boolean;
  pickupAvailable: boolean;
};

export type ProductOption = {
  productOptionID: number;
  name: string;
  sortOrder: number;
  values: { optionValueID: number; value: string; sortOrder: number }[];
};

// Sắp xếp backend hỗ trợ (ProductQueryDto.SortBy)
export const PRODUCT_SORTS = {
  newest: { label: "Mới nhất", sortBy: "newest", descending: undefined },
  bestSelling: { label: "Bán chạy", sortBy: "sold", descending: true },
  priceAsc: { label: "Giá tăng dần", sortBy: "price", descending: false },
  priceDesc: { label: "Giá giảm dần", sortBy: "price", descending: true },
  name: { label: "Tên A → Z", sortBy: "name", descending: false },
} as const;

export type ProductSortKey = keyof typeof PRODUCT_SORTS;

export type ProductQuery = {
  categoryId?: number;
  search?: string;
  sort?: ProductSortKey;
  inStock?: boolean;
  page?: number;
  pageSize?: number;
};
