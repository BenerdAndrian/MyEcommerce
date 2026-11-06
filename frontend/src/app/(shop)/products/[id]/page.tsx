import { ChevronRight } from "lucide-react";
import type { Metadata } from "next";
import Link from "next/link";
import { notFound } from "next/navigation";
import { Suspense } from "react";
import { Badge, Skeleton } from "@/components/ui/feedback";
import { getCategories, getProductDetail, getProducts } from "@/features/catalog/catalog-api";
import { ProductGrid } from "@/features/catalog/product-card";
import { ProductGallery } from "@/features/catalog/product-gallery";
import { SelectedVariantProvider } from "@/features/catalog/selected-variant";
import { initialSelection, resolveVariant } from "@/features/catalog/variant-selection";
import { ProductPurchase } from "@/features/cart/product-purchase";
import type { Category } from "@/features/catalog/types";
import { SectionHeading } from "@/features/home/section-heading";
import { ProductReviews } from "@/features/reviews/product-reviews";

type Params = Promise<{ id: string }>;

const RELATED_COUNT = 4;

function parseId(raw: string): number | null {
  const id = Number(raw);
  return Number.isInteger(id) && id > 0 ? id : null;
}

export async function generateMetadata({ params }: { params: Params }): Promise<Metadata> {
  const id = parseId((await params).id);
  const detail = id ? await getProductDetail(id).catch(() => null) : null;
  if (!detail) return { title: "Không tìm thấy sản phẩm" };
  return {
    title: detail.product.productName,
    description: detail.product.description ?? undefined,
    openGraph: detail.product.primaryImageUrl ? { images: [detail.product.primaryImageUrl] } : undefined,
  };
}

export default function ProductDetailPage({ params }: { params: Params }) {
  return (
    <div className="mx-auto max-w-7xl px-4 py-8">
      <Suspense fallback={<DetailSkeleton />}>
        <ProductDetail params={params} />
      </Suspense>
    </div>
  );
}

async function ProductDetail({ params }: { params: Params }) {
  const id = parseId((await params).id);
  const detail = id ? await getProductDetail(id) : null;
  if (!detail) notFound();

  const { product, images, variants, options } = detail;
  const [categories, related] = await Promise.all([
    getCategories().catch(() => [] as Category[]),
    getProducts({ categoryId: product.categoryID, sort: "bestSelling", pageSize: RELATED_COUNT + 1 }).catch(() => null),
  ]);
  const category = categories.find((item) => item.categoryID === product.categoryID);
  // Phiên bản chọn sẵn (cùng luật với PurchasePanel) → bộ ảnh mở đúng ảnh của phiên bản đó ngay từ đầu
  const initialVariantId =
    resolveVariant(variants, options, initialSelection(variants, options, product.defaultVariantId))
      ?.productVariantID ?? null;
  const relatedItems = (related?.items ?? [])
    .filter((item) => item.productID !== product.productID)
    .slice(0, RELATED_COUNT);
  const gallery =
    images.length > 0
      ? images
      : product.primaryImageUrl
        ? [
            {
              productImageId: 0,
              productVariantId: null,
              url: product.primaryImageUrl,
              isPrimary: true,
              displayOrder: 0,
            },
          ]
        : [];

  return (
    <div className="space-y-20">
      <div className="space-y-6">
        <nav aria-label="Đường dẫn" className="flex items-center gap-1 text-xs text-muted-foreground">
          <Link href="/" className="hover:text-foreground">
            Trang chủ
          </Link>
          <ChevronRight className="size-3" />
          <Link href="/products" className="hover:text-foreground">
            Sản phẩm
          </Link>
          {category ? (
            <>
              <ChevronRight className="size-3" />
              <Link href={`/products?category=${category.categoryID}`} className="hover:text-foreground">
                {category.categoryName}
              </Link>
            </>
          ) : null}
        </nav>

        <SelectedVariantProvider initialVariantId={initialVariantId}>
          <div className="grid gap-10 lg:grid-cols-2">
            <ProductGallery images={gallery} name={product.productName} />

            <div className="space-y-6 lg:pt-4">
              <div className="space-y-3">
                {category ? <p className="eyebrow">{category.categoryName}</p> : null}
                <h1 className="display text-4xl md:text-5xl">{product.productName}</h1>
                <div className="flex flex-wrap gap-2">
                  {product.onStock ? <Badge tone="success">Còn hàng</Badge> : <Badge tone="ink">Tạm hết hàng</Badge>}
                  {product.soldQuantity > 0 ? (
                    <Badge tone="accent">Đã bán {product.soldQuantity.toLocaleString("vi-VN")}</Badge>
                  ) : null}
                </div>
              </div>

              <ProductPurchase product={product} variants={variants} options={options} />

              {product.description ? (
                <div className="space-y-2 border-t border-border pt-6">
                  <p className="eyebrow">Mô tả</p>
                  <p className="whitespace-pre-line text-sm leading-relaxed text-foreground/80">
                    {product.description}
                  </p>
                </div>
              ) : null}
            </div>
          </div>
        </SelectedVariantProvider>
      </div>

      <ProductReviews productId={product.productID} />

      {relatedItems.length > 0 ? (
        <section>
          <SectionHeading
            eyebrow="Cùng danh mục"
            title="Có thể bạn cũng thích"
            href={`/products?category=${product.categoryID}`}
          />
          <ProductGrid products={relatedItems} />
        </section>
      ) : null}
    </div>
  );
}

function DetailSkeleton() {
  return (
    <div className="grid gap-10 lg:grid-cols-2">
      <Skeleton className="aspect-square rounded-3xl" />
      <div className="space-y-4">
        <Skeleton className="h-12 w-3/4" />
        <Skeleton className="h-8 w-40" />
        <Skeleton className="h-24 w-full" />
      </div>
    </div>
  );
}
