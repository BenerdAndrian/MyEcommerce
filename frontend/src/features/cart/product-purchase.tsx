"use client";

import { PurchasePanel } from "@/features/catalog/purchase-panel";
import { ProductOffers, ProductOffersProvider } from "@/features/catalog/product-offers";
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
    <ProductOffersProvider productIds={[props.product.productID]}>
      <PurchasePanel {...props}>
        {(variant) => (
          <div className="space-y-3">
            <AddToCart
              product={props.product}
              variant={variant}
              optionLabels={variant ? optionLabels(props.options, variant) : []}
              // Khóa theo tồn của đúng phiên bản đang chọn (chưa chọn được phiên bản → theo cả sản phẩm)
              disabled={variant ? !variant.onStock : !props.product.onStock}
            >
              {(quantity) => (
                <ProductOffers
                  productId={props.product.productID}
                  variantId={variant?.productVariantID ?? null}
                  quantity={quantity}
                />
              )}
            </AddToCart>
            <WishlistButton product={props.product} className="[&_button]:w-full" />
          </div>
        )}
      </PurchasePanel>
    </ProductOffersProvider>
  );
}

// "Tên tùy chọn: giá trị" của biến thể (dùng cho giỏ của khách chưa đăng nhập)
function optionLabels(options: ProductOption[], variant: ProductVariant): string[] {
  return options.flatMap((option) => {
    const value = option.values.find((entry) => variant.optionValues.includes(entry.optionValueID));
    return value ? [`${option.name}: ${value.value}`] : [];
  });
}
