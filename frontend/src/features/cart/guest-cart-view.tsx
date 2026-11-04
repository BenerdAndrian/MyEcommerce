"use client";

import { ArrowRight, ShoppingBag, Trash2 } from "lucide-react";
import Link from "next/link";
import { EmptyState } from "@/components/common/data-display";
import { QuantityStepper } from "@/components/common/quantity-stepper";
import { Button } from "@/components/ui/button";
import { Alert } from "@/components/ui/feedback";
import { useRequireLogin } from "@/features/auth/login-required";
import { ProductImage } from "@/features/catalog/product-image";
import { formatMoney } from "@/lib/format";
import { SummaryRow } from "./cart-view";
import { guestCart, setGuestQuantity, type GuestCartItem } from "./guest-cart";

// Giỏ của khách chưa đăng nhập (lưu trên trình duyệt): đổi số lượng, xóa; "Thanh toán" → hộp thoại cần đăng nhập.
// Giá ở đây là giá lúc thêm, chỉ để tham khảo: sau khi đăng nhập giỏ chuyển vào tài khoản và backend tính lại.
export function GuestCartView() {
  const items = guestCart.use();
  const requireLogin = useRequireLogin();
  const subtotal = items.reduce((sum, item) => sum + item.price * item.quantity, 0);
  const count = items.reduce((sum, item) => sum + item.quantity, 0);

  if (items.length === 0) {
    return (
      <EmptyState
        icon={ShoppingBag}
        title="Giỏ hàng đang trống"
        description="Thêm vài sản phẩm bạn thích rồi quay lại đây để thanh toán."
        action={
          <Button asChild>
            <Link href="/products">Tiếp tục mua sắm</Link>
          </Button>
        }
      />
    );
  }

  const update = (productVariantId: number, quantity: number) =>
    guestCart.set((current) => setGuestQuantity(current, productVariantId, quantity));

  return (
    <div className="grid grid-cols-1 gap-8 lg:grid-cols-[1fr_360px]">
      <section aria-label="Sản phẩm trong giỏ" className="space-y-4">
        <Alert tone="info" title="Giỏ hàng đang lưu trên trình duyệt này.">
          Đăng nhập để thanh toán; các sản phẩm sẽ được chuyển vào tài khoản của bạn.
        </Alert>
        <ul className="divide-y divide-border rounded-2xl border border-border bg-card">
          {items.map((item) => (
            <GuestCartRow
              key={item.productVariantId}
              item={item}
              onQuantity={(quantity) => update(item.productVariantId, quantity)}
              onRemove={() => update(item.productVariantId, 0)}
            />
          ))}
        </ul>
      </section>

      <aside className="space-y-4 lg:sticky lg:top-32 lg:self-start">
        <div className="space-y-4 rounded-2xl bg-ink p-6 text-ink-foreground">
          <p className="display text-2xl">Tóm tắt</p>
          <dl className="space-y-2 text-sm">
            <SummaryRow label={`Tạm tính (${count} sản phẩm)`} value={formatMoney(subtotal)} />
            <SummaryRow label="Khuyến mại" value="Áp dụng sau khi đăng nhập" muted />
            <SummaryRow label="Phí vận chuyển" value="Tính ở bước thanh toán" muted />
          </dl>
          <Button
            variant="accent"
            size="lg"
            className="w-full"
            onClick={() => requireLogin("Đăng nhập để thanh toán giỏ hàng.", "/cart")}
          >
            Thanh toán <ArrowRight />
          </Button>
        </div>
        <Link href="/products" className="block text-center text-sm font-semibold underline-offset-4 hover:underline">
          Tiếp tục mua sắm
        </Link>
      </aside>
    </div>
  );
}

function GuestCartRow({
  item,
  onQuantity,
  onRemove,
}: {
  item: GuestCartItem;
  onQuantity: (quantity: number) => void;
  onRemove: () => void;
}) {
  return (
    <li className="flex gap-4 p-4">
      <Link href={`/products/${item.productId}`} className="shrink-0 overflow-hidden rounded-xl">
        <ProductImage src={item.imageUrl} alt={item.productName} sizes="96px" className="size-20 sm:size-24" />
      </Link>
      <div className="flex min-w-0 flex-1 flex-col gap-2 sm:flex-row sm:items-start sm:justify-between">
        <div className="min-w-0 space-y-1">
          <Link href={`/products/${item.productId}`} className="line-clamp-2 font-semibold hover:underline">
            {item.productName}
          </Link>
          {item.options.length > 0 ? <p className="text-xs text-muted-foreground">{item.options.join(" · ")}</p> : null}
          <p className="text-sm tabular-nums text-muted-foreground">{formatMoney(item.price)}</p>
        </div>
        <div className="flex items-center gap-3 sm:flex-col sm:items-end">
          <QuantityStepper value={item.quantity} onChange={onQuantity} size="sm" />
          <p className="font-bold tabular-nums">{formatMoney(item.price * item.quantity)}</p>
          <button
            type="button"
            onClick={onRemove}
            className="ml-auto flex items-center gap-1 text-xs text-muted-foreground hover:text-danger sm:ml-0"
          >
            <Trash2 className="size-3.5" /> Xóa
          </button>
        </div>
      </div>
    </li>
  );
}
