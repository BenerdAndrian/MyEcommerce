"use client";

import { PurchasePanel } from "@/features/catalog/purchase-panel";
import type { ProductOption, ProductSummary, ProductVariant } from "@/features/catalog/types";
import { WishlistButton } from "@/features/wishlist/wishlist-button";
import { AddToCart } from "./add-to-cart";

// Ghép khối chọn phiên bản (catalog) với nút thêm vào giỏ / mua ngay (cart) + yêu thích (wishlist) phía client:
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
          <AddToCart
            product={props.product}
            variant={variant}
            optionLabels={variant ? optionLabels(props.options, variant) : []}
            disabled={!props.product.onStock}
          />
          <WishlistButton product={props.product} className="[&_button]:w-full" />
        </div>
      )}
    </PurchasePanel>
  );
}

// "Tên tùy chọn: giá trị" của biến thể (dùng cho giỏ của khách chưa đăng nhập)
function optionLabels(options: ProductOption[], variant: ProductVariant): string[] {
  return options.flatMap((option) => {
    const value = option.values.find((entry) => variant.optionValues.includes(entry.optionValueID));
    return value ? [`${option.name}: ${value.value}`] : [];
  });
}
