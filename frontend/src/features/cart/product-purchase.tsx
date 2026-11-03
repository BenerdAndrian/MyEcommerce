"use client";

import { PurchasePanel } from "@/features/catalog/purchase-panel";
import type { ProductOption, ProductSummary, ProductVariant } from "@/features/catalog/types";
import { AddToCart } from "./add-to-cart";

// Ghép khối chọn phiên bản (catalog) với nút thêm vào giỏ (cart) phía client:
// Server Component không truyền được hàm render sang client, nên ghép ở đây.
export function ProductPurchase(props: {
  product: ProductSummary;
  variants: ProductVariant[];
  options: ProductOption[];
}) {
  return (
    <PurchasePanel {...props}>
      {(variant) => <AddToCart variantId={variant?.productVariantID ?? null} disabled={!props.product.onStock} />}
    </PurchasePanel>
  );
}
