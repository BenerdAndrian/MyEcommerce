import type { Metadata } from "next";
import Link from "next/link";
import { Suspense } from "react";
import { EmptyState } from "@/components/common/data-display";
import { LinkPagination } from "@/components/common/link-pagination";
import { Alert, Skeleton } from "@/components/ui/feedback";
import { getCategories, getProducts } from "@/features/catalog/catalog-api";
import { ProductGrid } from "@/features/catalog/product-card";
import { parseProductQuery, productsHref } from "@/features/catalog/product-filters";
import { PRODUCT_SORTS, type Category, type ProductQuery, type ProductSortKey } from "@/features/catalog/types";
import { cn } from "@/lib/cn";

export const metadata: Metadata = { title: "Sản phẩm" };

type SearchParams = Promise<Record<string, string | string[] | undefined>>;

// searchParams là dữ liệu lúc request → phần đọc nó nằm trong Suspense; khung trang vẫn prerender
export default function ProductsPage({ searchParams }: { searchParams: SearchParams }) {
  return (
    <div className="mx-auto max-w-7xl px-4 py-10">
      <Suspense fallback={<ProductsSkeleton />}>
        <ProductsContent searchParams={searchParams} />
      </Suspense>
    </div>
  );
}

async function ProductsContent({ searchParams }: { searchParams: SearchParams }) {
  const query = parseProductQuery(await searchParams);
  const [categories, result] = await Promise.all([
    getCategories().catch(() => [] as Category[]),
    getProducts(query).catch(() => null),
  ]);
  const category = categories.find((item) => item.categoryID === query.categoryId);
  const title = query.search ? `Kết quả cho “${query.search}”` : (category?.categoryName ?? "Tất cả sản phẩm");

  return (
    <div className="space-y-8">
      <header className="space-y-3">
        <p className="eyebrow">{category?.categoryDescription ?? "Cửa hàng"}</p>
        <h1 className="display text-4xl md:text-5xl">{title}</h1>
      </header>

      <div className="grid grid-cols-1 gap-8 lg:grid-cols-[220px_1fr]">
        <CategoryFilter categories={categories} query={query} />

        <section className="space-y-6" aria-label="Danh sách sản phẩm">
          <Toolbar query={query} totalItems={result?.totalItems} />
          {!result ? (
            <Alert tone="warning" title="Chưa tải được sản phẩm. Vui lòng thử lại sau." />
          ) : result.items.length === 0 ? (
            <EmptyState
              title="Không có sản phẩm phù hợp"
              description="Thử bỏ bớt bộ lọc hoặc tìm bằng từ khóa khác."
              action={
                <Link href="/products" className="text-sm font-semibold underline underline-offset-4">
                  Xem tất cả sản phẩm
                </Link>
              }
            />
          ) : (
            <>
              <ProductGrid products={result.items} priorityCount={4} />
              <LinkPagination
                currentPage={result.currentPage}
                totalPages={result.totalPages}
                hrefFor={(page) => productsHref(query, { page })}
              />
            </>
          )}
        </section>
      </div>
    </div>
  );
}

function CategoryFilter({ categories, query }: { categories: Category[]; query: ProductQuery }) {
  const items = [
    { id: undefined, name: "Tất cả" },
    ...categories.map((c) => ({ id: c.categoryID, name: c.categoryName })),
  ];
  return (
    <nav aria-label="Lọc theo danh mục" className="lg:sticky lg:top-32 lg:self-start">
      <p className="eyebrow mb-3 hidden lg:block">Danh mục</p>
      <ul className="-mx-4 flex gap-2 overflow-x-auto px-4 [scrollbar-width:none] lg:mx-0 lg:flex-col lg:gap-1 lg:px-0">
        {items.map((item) => {
          const active = item.id === query.categoryId;
          return (
            <li key={item.id ?? "all"} className="shrink-0">
              <Link
                href={productsHref(query, { categoryId: item.id })}
                aria-current={active ? "page" : undefined}
                className={cn(
                  "block rounded-full px-4 py-2 text-sm font-medium transition-colors lg:rounded-xl",
                  active ? "bg-ink text-ink-foreground" : "bg-muted hover:bg-secondary lg:bg-transparent",
                )}
              >
                {item.name}
              </Link>
            </li>
          );
        })}
      </ul>
    </nav>
  );
}

function Toolbar({ query, totalItems }: { query: ProductQuery; totalItems?: number }) {
  return (
    <div className="flex flex-wrap items-center justify-between gap-3 border-b border-border pb-4">
      <p className="text-sm text-muted-foreground">
        {totalItems === undefined ? "" : `${totalItems.toLocaleString("vi-VN")} sản phẩm`}
      </p>
      <div className="flex flex-wrap items-center gap-2">
        <Link
          href={productsHref(query, { inStock: !query.inStock })}
          aria-pressed={query.inStock}
          className={cn(
            "rounded-full border px-4 py-1.5 text-xs font-semibold",
            query.inStock ? "border-ink bg-ink text-ink-foreground" : "border-border hover:border-foreground",
          )}
        >
          Còn hàng
        </Link>
        <span className="mx-1 hidden h-5 w-px bg-border sm:block" aria-hidden />
        {(Object.keys(PRODUCT_SORTS) as ProductSortKey[]).map((key) => (
          <Link
            key={key}
            href={productsHref(query, { sort: key })}
            aria-current={query.sort === key ? "true" : undefined}
            className={cn(
              "rounded-full px-3 py-1.5 text-xs font-semibold",
              query.sort === key ? "bg-accent text-accent-foreground" : "text-muted-foreground hover:text-foreground",
            )}
          >
            {PRODUCT_SORTS[key].label}
          </Link>
        ))}
      </div>
    </div>
  );
}

function ProductsSkeleton() {
  return (
    <div className="space-y-8">
      <Skeleton className="h-12 w-72" />
      <div className="grid grid-cols-2 gap-4 sm:grid-cols-3 lg:grid-cols-4">
        {Array.from({ length: 8 }, (_, index) => (
          <Skeleton key={index} className="aspect-square" />
        ))}
      </div>
    </div>
  );
}
