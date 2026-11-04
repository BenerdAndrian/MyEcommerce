"use client";

import { PurchasePanel } from "@/features/catalog/purchase-panel";
import type { ProductOption, ProductSummary, ProductVariant } from "@/features/catalog/types";
import { WishlistButton } from "@/features/wishlist/wishlist-button";
import { AddToCart } from "./add-to-cart";

// Ghép khối chọn phiên bản (catalog) với nút thêm vào giỏ (cart) + yêu thích (wishlist) phía client:
// Server Component không truyền được hàm render sang client, nên ghép ở đây.
export function ProductPurchase(props: {
  product: ProductSummary;
  variants: ProductVariant[];
  options: ProductOption[];
}) {
  return (
    <PurchasePanel {...props}>
      {(variant) => (
        <div className="space-y-3">
          <AddToCart variantId={variant?.productVariantID ?? null} disabled={!props.product.onStock} />
          <WishlistButton productId={props.product.productID} className="[&_button]:w-full" />
        </div>
      )}
    </PurchasePanel>
  );
}
