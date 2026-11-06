import Link from "next/link";
import { Badge } from "@/components/ui/feedback";
import { formatMoney } from "@/lib/format";
import { ProductImage } from "./product-image";
import { ProductOfferBadges, ProductOffersProvider } from "./product-offers";
import type { ProductSummary } from "./types";

// Thẻ sản phẩm trong lưới: ảnh vuông bo góc, nhãn trạng thái, tên, giá (một giá hoặc khoảng giá theo biến thể).
export function ProductCard({ product, priority }: { product: ProductSummary; priority?: boolean }) {
  const href = `/products/${product.productID}`;
  const hasRange = product.maxPrice > product.minPrice;

  return (
    <article className="group flex flex-col gap-3">
      <Link href={href} className="relative block overflow-hidden rounded-2xl">
        <ProductImage
          src={product.primaryImageUrl}
          alt={product.productName}
          sizes="(min-width: 1024px) 25vw, (min-width: 640px) 33vw, 50vw"
          priority={priority}
          className="aspect-square"
        />
        <div className="absolute left-3 top-3 flex gap-1.5">
          {!product.onStock ? <Badge tone="ink">Hết hàng</Badge> : null}
          {product.onStock && product.soldQuantity > 0 ? <Badge tone="accent">Bán chạy</Badge> : null}
        </div>
      </Link>
      <div className="space-y-1">
        <h3 className="line-clamp-2 text-sm font-semibold leading-snug">
          <Link href={href} className="hover:underline">
            {product.productName}
          </Link>
        </h3>
        <p className="text-sm font-bold tabular-nums">
          {hasRange ? `Từ ${formatMoney(product.minPrice)}` : formatMoney(product.minPrice)}
        </p>
        <ProductOfferBadges productId={product.productID} />
      </div>
    </article>
  );
}

export function ProductGrid({ products, priorityCount = 0 }: { products: ProductSummary[]; priorityCount?: number }) {
  return (
    <ProductOffersProvider productIds={products.map((product) => product.productID)}>
      <div className="grid grid-cols-2 gap-x-4 gap-y-8 sm:grid-cols-3 lg:grid-cols-4">
        {products.map((product, index) => (
          <ProductCard key={product.productID} product={product} priority={index < priorityCount} />
        ))}
      </div>
    </ProductOffersProvider>
  );
}
