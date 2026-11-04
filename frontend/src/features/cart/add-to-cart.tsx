"use client";

import { useMutation, useQueryClient } from "@tanstack/react-query";
import { ShoppingBag, Zap } from "lucide-react";
import Link from "next/link";
import { useRouter } from "next/navigation";
import { useEffect, useState } from "react";
import { QuantityStepper } from "@/components/common/quantity-stepper";
import { Button } from "@/components/ui/button";
import { Alert } from "@/components/ui/feedback";
import { useRequireLogin } from "@/features/auth/login-required";
import { useSession } from "@/features/auth/session-context";
import type { ProductSummary, ProductVariant } from "@/features/catalog/types";
import { buyNowHref } from "@/features/checkout/buy-now";
import { bumpUnseen } from "@/features/layout/unseen-badges";
import { api } from "@/lib/api/client";
import { errorMessage } from "@/lib/api/errors";
import { hasRole } from "@/lib/auth/roles";
import { CART_QUERY_KEY, useCart } from "./cart-api";
import { addGuestItem, guestCart } from "./guest-cart";

// Thời gian hiện thông báo "Đã thêm vào giỏ" rồi tự ẩn
const ADDED_NOTICE_MS = 4000;

// Khối mua của trang sản phẩm: chọn số lượng, "Thêm vào giỏ", "Mua ngay".
// - Khách chưa đăng nhập: thêm vào giỏ lưu trên trình duyệt (GuestSync chuyển vào tài khoản sau khi đăng nhập);
//   "Mua ngay" hiện hộp thoại cần đăng nhập.
// - Khách hàng đã đăng nhập: POST /api/Cart/items; "Mua ngay" tạo phiên thanh toán riêng cho đúng biến thể này
//   (trang /checkout?buyNow=… gọi POST /api/Checkout/{variantId}), không đụng tới giỏ.
// - "Trong giỏ đã có N" đọc từ giỏ hiện tại (không giữ trạng thái cũ) → xóa khỏi giỏ thì dòng này cũng mất.
export function AddToCart({
  product,
  variant,
  optionLabels,
  disabled,
}: {
  product: ProductSummary;
  variant: ProductVariant | null;
  optionLabels: string[];
  disabled?: boolean;
}) {
  const { user } = useSession();
  const requireLogin = useRequireLogin();
  const router = useRouter();
  const queryClient = useQueryClient();
  const [quantity, setQuantity] = useState(1);
  const [addedNotice, setAddedNotice] = useState<number | null>(null);

  const isCustomer = user !== null && hasRole(user.roles, "Customer");
  const staffOnly = user !== null && !isCustomer;
  const cart = useCart(isCustomer);
  const guestItems = guestCart.use();
  const variantId = variant?.productVariantID ?? null;
  const inCart =
    variantId === null
      ? 0
      : isCustomer
        ? (cart.data ?? [])
            .filter((item) => item.productVariantID === variantId)
            .reduce((sum, item) => sum + item.quantity, 0)
        : user === null
          ? (guestItems.find((item) => item.productVariantId === variantId)?.quantity ?? 0)
          : 0;

  // Thông báo thành công chỉ hiện ít giây, không còn lại khi quay lại trang sau đó
  useEffect(() => {
    if (addedNotice === null) return;
    const timer = window.setTimeout(() => setAddedNotice(null), ADDED_NOTICE_MS);
    return () => window.clearTimeout(timer);
  }, [addedNotice]);

  const add = useMutation({
    mutationFn: async () => {
      await api.POST("/api/Cart/items", { body: { productVariantId: variantId!, quantity } });
    },
    onSuccess: () => {
      bumpUnseen("cart");
      setAddedNotice(quantity);
      return queryClient.invalidateQueries({ queryKey: CART_QUERY_KEY });
    },
  });

  const canBuy = variant !== null && !disabled && !staffOnly;

  function addToCart() {
    if (!variant) return;
    add.reset();
    if (user === null) {
      guestCart.set((items) =>
        addGuestItem(items, {
          productVariantId: variant.productVariantID,
          productId: product.productID,
          productName: product.productName,
          imageUrl: product.primaryImageUrl,
          price: variant.price,
          quantity,
          options: optionLabels,
        }),
      );
      bumpUnseen("cart");
      setAddedNotice(quantity);
      return;
    }
    add.mutate();
  }

  return (
    <div className="space-y-3">
      <div className="flex flex-wrap items-center gap-3">
        <QuantityStepper value={quantity} onChange={setQuantity} />
        {inCart > 0 ? (
          <Link href="/cart" className="text-xs font-medium text-muted-foreground underline-offset-4 hover:underline">
            Trong giỏ đã có {inCart}
          </Link>
        ) : null}
      </div>
      <div className="grid gap-2 sm:grid-cols-2">
        <Button size="lg" variant="outline" disabled={!canBuy} loading={add.isPending} onClick={addToCart}>
          <ShoppingBag /> {disabled ? "Tạm hết hàng" : "Thêm vào giỏ"}
        </Button>
        <Button
          size="lg"
          disabled={!canBuy}
          onClick={() => {
            if (user === null) {
              requireLogin("Đăng nhập để mua ngay sản phẩm này.");
              return;
            }
            // Trang thanh toán tạo phiên mua ngay (kèm bước thêm địa chỉ nếu chưa có)
            if (variantId !== null) router.push(buyNowHref({ productVariantId: variantId, quantity }));
          }}
        >
          <Zap /> Mua ngay
        </Button>
      </div>
      {staffOnly ? (
        <p className="text-xs text-muted-foreground">Tài khoản nhân viên không mua hàng trên cửa hàng.</p>
      ) : null}
      {addedNotice !== null ? (
        <Alert tone="success" title={`Đã thêm ${addedNotice} sản phẩm vào giỏ hàng.`}>
          <Link href="/cart" className="font-semibold text-foreground underline underline-offset-4">
            Xem giỏ hàng
          </Link>
        </Alert>
      ) : null}
      {add.isError ? <Alert tone="danger" title={errorMessage(add.error)} /> : null}
    </div>
  );
}
