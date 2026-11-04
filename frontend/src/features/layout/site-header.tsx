import Link from "next/link";
import { AccountMenu } from "@/features/auth/account-menu";
import { getCategories } from "@/features/catalog/catalog-api";
import type { Category } from "@/features/catalog/types";
import { shopName } from "@/lib/shop";
import { SearchBox } from "./search-box";

// Số danh mục hiện trên thanh điều hướng; còn lại xem ở trang Sản phẩm
const NAV_CATEGORY_LIMIT = 6;

async function loadCategories(): Promise<Category[]> {
  try {
    return await getCategories();
  } catch {
    // Backend lỗi: vẫn hiện header (chỉ thiếu danh mục), không làm hỏng cả trang
    return [];
  }
}

export async function SiteHeader() {
  const categories = (await loadCategories()).slice(0, NAV_CATEGORY_LIMIT);

  return (
    <header className="sticky top-0 z-30 bg-background/95 backdrop-blur">
      <div className="bg-ink text-ink-foreground">
        <p className="mx-auto max-w-7xl truncate px-4 py-2 text-center text-[0.6875rem] font-medium uppercase tracking-[0.14em]">
          Giao hàng toàn quốc · Thanh toán VNPay an toàn · Theo dõi đơn hàng mọi lúc
        </p>
      </div>
      <div className="border-b border-border">
        <div className="mx-auto flex h-16 max-w-7xl items-center gap-4 px-4">
          <Link href="/" className="display shrink-0 text-2xl">
            {shopName}
          </Link>
          <nav aria-label="Danh mục" className="hidden min-w-0 items-center gap-5 text-sm font-medium xl:flex">
            <Link href="/products" className="whitespace-nowrap hover:underline underline-offset-4">
              Tất cả
            </Link>
            {categories.map((category) => (
              <Link
                key={category.categoryID}
                href={`/products?category=${category.categoryID}`}
                className="whitespace-nowrap hover:underline underline-offset-4"
              >
                {category.categoryName}
              </Link>
            ))}
          </nav>
          <SearchBox className="ml-auto hidden w-full max-w-xs md:block" />
          <div className="ml-auto md:ml-0">
            <AccountMenu />
          </div>
        </div>
        {/* Màn hẹp: ô tìm kiếm (điện thoại) + danh mục cuộn ngang (tới khi đủ chỗ cho thanh danh mục ở trên) */}
        <div className="mx-auto max-w-7xl space-y-3 px-4 pb-3 xl:hidden">
          <SearchBox className="md:hidden" />
          <nav aria-label="Danh mục" className="-mx-4 flex gap-2 overflow-x-auto px-4 text-sm [scrollbar-width:none]">
            <Link href="/products" className="shrink-0 rounded-full bg-ink px-3 py-1.5 font-medium text-ink-foreground">
              Tất cả
            </Link>
            {categories.map((category) => (
              <Link
                key={category.categoryID}
                href={`/products?category=${category.categoryID}`}
                className="shrink-0 rounded-full bg-muted px-3 py-1.5 font-medium"
              >
                {category.categoryName}
              </Link>
            ))}
          </nav>
        </div>
      </div>
    </header>
  );
}
