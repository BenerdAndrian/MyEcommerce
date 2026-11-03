import { Alert } from "@/components/ui/feedback";
import { getCategories, getProducts } from "@/features/catalog/catalog-api";
import { CategoryTile } from "@/features/catalog/category-tile";
import { ProductGrid } from "@/features/catalog/product-card";
import type { Category, ProductSummary } from "@/features/catalog/types";
import { HomeHero } from "@/features/home/home-hero";
import { SectionHeading } from "@/features/home/section-heading";
import { ServiceBanner } from "@/features/home/service-banner";

const HOME_CATEGORY_COUNT = 4;
const HOME_PRODUCT_COUNT = 8;

// Backend lỗi ở một khu → khu đó báo lỗi, phần còn lại của trang vẫn hiện
async function safely<T>(load: () => Promise<T>): Promise<T | null> {
  try {
    return await load();
  } catch {
    return null;
  }
}

export default async function HomePage() {
  const [categories, bestSellers, newest] = await Promise.all([
    safely(getCategories),
    safely(() => getProducts({ sort: "bestSelling", pageSize: HOME_PRODUCT_COUNT })),
    safely(() => getProducts({ sort: "newest", pageSize: HOME_PRODUCT_COUNT })),
  ]);
  const featured =
    [...(bestSellers?.items ?? []), ...(newest?.items ?? [])].find((product) => product.primaryImageUrl) ?? null;

  return (
    <div className="space-y-20 pb-4">
      <HomeHero featured={featured} />

      <section className="mx-auto max-w-7xl px-4">
        <SectionHeading eyebrow="Danh mục" title="Bắt đầu từ thứ bạn cần" href="/products" />
        <CategorySection categories={categories} />
      </section>

      <section className="mx-auto max-w-7xl px-4">
        <SectionHeading eyebrow="Được chọn nhiều nhất" title="Bán chạy" href="/products?sort=bestSelling" />
        <ProductSection products={bestSellers?.items} priorityCount={4} />
      </section>

      <ServiceBanner />

      <section className="mx-auto max-w-7xl px-4">
        <SectionHeading eyebrow="Vừa lên kệ" title="Hàng mới" href="/products?sort=newest" />
        <ProductSection products={newest?.items} />
      </section>
    </div>
  );
}

function CategorySection({ categories }: { categories: Category[] | null }) {
  if (!categories) return <Alert tone="warning" title="Chưa tải được danh mục. Vui lòng thử lại sau." />;
  return (
    <div className="grid grid-cols-2 gap-4 lg:grid-cols-4">
      {categories.slice(0, HOME_CATEGORY_COUNT).map((category) => (
        <CategoryTile key={category.categoryID} category={category} />
      ))}
    </div>
  );
}

function ProductSection({ products, priorityCount }: { products?: ProductSummary[]; priorityCount?: number }) {
  if (!products) return <Alert tone="warning" title="Chưa tải được sản phẩm. Vui lòng thử lại sau." />;
  return <ProductGrid products={products} priorityCount={priorityCount} />;
}
