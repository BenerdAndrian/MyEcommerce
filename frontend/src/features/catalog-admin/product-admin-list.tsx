"use client";

import { Plus, Search } from "lucide-react";
import Link from "next/link";
import { useRouter, useSearchParams } from "next/navigation";
import { useState } from "react";
import { StatusBadge } from "@/components/common/data-display";
import { DataTable, type Column } from "@/components/common/data-table";
import { Pagination } from "@/components/common/pagination";
import { Button } from "@/components/ui/button";
import { Alert, Badge } from "@/components/ui/feedback";
import { Input, Select } from "@/components/ui/input";
import { ProductImage } from "@/features/catalog/product-image";
import { errorMessage } from "@/lib/api/errors";
import { formatMoney, formatNumber } from "@/lib/format";
import { useAdminProducts, useProductMutations, type AdminProduct, type AdminProductQuery } from "./product-admin-api";
import { adminProductsHref, parseAdminProductQuery } from "./product-admin-filters";
import { PRODUCT_TYPE } from "./product-rules";
import { useAdminBrands, useAdminCategories } from "./taxonomy-api";

function priceRange(product: AdminProduct) {
  if (product.maxPrice === 0) return <span className="text-muted-foreground">Chưa có phiên bản</span>;
  return product.minPrice === product.maxPrice
    ? formatMoney(product.minPrice)
    : `${formatMoney(product.minPrice)} – ${formatMoney(product.maxPrice)}`;
}

// Danh sách sản phẩm (Admin): tìm theo tên, lọc danh mục / thương hiệu / trạng thái bán, bật / tắt bán ngay trên dòng
export function ProductAdminList() {
  const router = useRouter();
  const query = parseAdminProductQuery(useSearchParams());
  const products = useAdminProducts(query);
  const categories = useAdminCategories();
  // Danh sách thương hiệu cho bộ lọc: lấy trang đầu (đủ cho cửa hàng nhỏ; nhiều hơn thì tìm theo tên ở màn Thương hiệu)
  const brands = useAdminBrands({ page: 1 });
  const { setActive } = useProductMutations();
  const [search, setSearch] = useState(query.search ?? "");

  const go = (patch: Partial<AdminProductQuery>) => router.replace(adminProductsHref(query, patch), { scroll: false });
  const categoryName = new Map((categories.data ?? []).map((item) => [item.categoryID, item.categoryName]));

  const columns: Column<AdminProduct>[] = [
    {
      key: "product",
      header: "Sản phẩm",
      cell: (product) => (
        <div className="flex min-w-60 items-center gap-3">
          <ProductImage
            src={product.primaryImageUrl}
            alt={product.productName}
            sizes="48px"
            className="size-12 shrink-0 rounded-lg"
          />
          <div>
            <Link href={`/admin/products/${product.productID}`} className="font-medium hover:underline">
              {product.productName}
            </Link>
            <p className="text-xs text-muted-foreground">
              #{product.productID} · {categoryName.get(product.categoryID) ?? "—"}
            </p>
          </div>
        </div>
      ),
    },
    { key: "price", header: "Giá", cell: priceRange, className: "whitespace-nowrap" },
    { key: "sold", header: "Đã bán", align: "right", cell: (product) => formatNumber(product.soldQuantity) },
    {
      key: "status",
      header: "Trạng thái",
      cell: (product) => (
        <div className="flex flex-wrap gap-1">
          <Badge tone={product.isActive ? "success" : "neutral"}>{product.isActive ? "Đang bán" : "Ngừng bán"}</Badge>
          {product.productType !== 0 ? <StatusBadge value={product.productType} map={PRODUCT_TYPE} /> : null}
          {!product.onStock ? <Badge tone="warning">Hết hàng</Badge> : null}
        </div>
      ),
    },
    {
      key: "actions",
      header: <span className="sr-only">Thao tác</span>,
      align: "right",
      cell: (product) => (
        <Button
          variant="outline"
          size="sm"
          loading={setActive.isPending && setActive.variables?.id === product.productID}
          onClick={() => setActive.mutate({ id: product.productID, active: !product.isActive })}
        >
          {product.isActive ? "Ngừng bán" : "Mở bán"}
        </Button>
      ),
    },
  ];

  return (
    <div className="space-y-4">
      <div className="flex flex-wrap items-end gap-3">
        <form
          role="search"
          className="flex min-w-64 flex-1 gap-2"
          onSubmit={(event) => {
            event.preventDefault();
            go({ search: search.trim() || undefined });
          }}
        >
          <Input
            aria-label="Tìm sản phẩm"
            placeholder="Tên sản phẩm"
            value={search}
            onChange={(event) => setSearch(event.target.value)}
          />
          <Button type="submit" variant="outline" size="icon" aria-label="Tìm">
            <Search />
          </Button>
        </form>
        <Select
          aria-label="Danh mục"
          className="w-44"
          value={query.categoryId ?? ""}
          onChange={(event) => go({ categoryId: Number(event.target.value) || undefined })}
        >
          <option value="">Mọi danh mục</option>
          {(categories.data ?? []).map((item) => (
            <option key={item.categoryID} value={item.categoryID}>
              {item.categoryName}
            </option>
          ))}
        </Select>
        <Select
          aria-label="Thương hiệu"
          className="w-44"
          value={query.brandId ?? ""}
          onChange={(event) => go({ brandId: Number(event.target.value) || undefined })}
        >
          <option value="">Mọi thương hiệu</option>
          {(brands.data?.items ?? []).map((item) => (
            <option key={item.id} value={item.id}>
              {item.name}
            </option>
          ))}
        </Select>
        <Select
          aria-label="Trạng thái bán"
          className="w-40"
          value={query.status}
          onChange={(event) => go({ status: event.target.value as AdminProductQuery["status"] })}
        >
          <option value="all">Tất cả</option>
          <option value="active">Đang bán</option>
          <option value="inactive">Ngừng bán</option>
        </Select>
        <Button asChild>
          <Link href="/admin/products/new">
            <Plus /> Thêm sản phẩm
          </Link>
        </Button>
      </div>

      {products.isError ? <Alert tone="danger" title={errorMessage(products.error)} /> : null}
      {setActive.isError ? <Alert tone="danger" title={errorMessage(setActive.error)} /> : null}

      <DataTable
        columns={columns}
        rows={products.data?.items}
        rowKey={(product) => product.productID}
        isLoading={products.isPending}
        emptyTitle="Không có sản phẩm phù hợp"
      />

      {products.data ? (
        <div className="flex items-center justify-between gap-4">
          <p className="text-sm text-muted-foreground">{products.data.totalItems} sản phẩm</p>
          <Pagination
            currentPage={products.data.currentPage}
            totalPages={products.data.totalPages}
            onPageChange={(page) => go({ page })}
          />
        </div>
      ) : null}
    </div>
  );
}
