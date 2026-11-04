"use client";

import { ArrowRight, ShoppingBag, Trash2 } from "lucide-react";
import Link from "next/link";
import { useRouter } from "next/navigation";
import { useState } from "react";
import { EmptyState } from "@/components/common/data-display";
import { QuantityStepper } from "@/components/common/quantity-stepper";
import { Button } from "@/components/ui/button";
import { Alert, Skeleton } from "@/components/ui/feedback";
import { useSession } from "@/features/auth/session-context";
import { ProductImage } from "@/features/catalog/product-image";
import { useMarkSeen } from "@/features/layout/unseen-badges";
import { api } from "@/lib/api/client";
import { errorMessage } from "@/lib/api/errors";
import { formatMoney } from "@/lib/format";
import { CartItemAddOns } from "./cart-addons";
import { useCart, useCartCalculation, useRemoveCartItem, useUpdateCartQuantity } from "./cart-api";
import { GuestCartView } from "./guest-cart-view";
import type { CartItem } from "./types";

// Trang giỏ hàng: chọn dòng muốn mua (mặc định chọn hết, dòng mới thêm cũng được chọn), đổi số lượng, xóa;
// tóm tắt giá theo khuyến mại tự động của backend; "Thanh toán" chốt danh sách chọn rồi sang /checkout.
// Chưa đăng nhập → giỏ lưu trên trình duyệt (GuestCartView). Mở trang = đã xem (xóa số đỏ trên header).
export function CartView() {
  const { user, isLoading } = useSession();
  useMarkSeen("cart");
  if (isLoading) return <CartSkeleton />;
  if (user === null) return <GuestCartView />;
  return <AccountCartView />;
}

function AccountCartView() {
  const router = useRouter();
  const cart = useCart();
  const updateQuantity = useUpdateCartQuantity();
  const removeItem = useRemoveCartItem();
  // Lưu dòng BỎ chọn thay vì dòng chọn: dòng mới thêm tự được chọn
  const [deselected, setDeselected] = useState<Set<number>>(new Set());
  const [checkoutError, setCheckoutError] = useState<string | null>(null);
  const [goingToCheckout, setGoingToCheckout] = useState(false);

  const items = cart.data ?? [];
  const selectedIds = items.map((item) => item.cartItemID).filter((id) => !deselected.has(id));
  const calculation = useCartCalculation(selectedIds);
  const selectedSubtotal = items
    .filter((item) => !deselected.has(item.cartItemID))
    .reduce((sum, item) => sum + item.subtotal + item.addOnAmount, 0);
  const discount = calculation.data?.totalDiscountAmount ?? 0;
  const mutationError = updateQuantity.error ?? removeItem.error;

  if (cart.isPending) return <CartSkeleton />;
  if (cart.isError) return <Alert tone="danger" title={errorMessage(cart.error)} />;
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

  const toggle = (id: number) =>
    setDeselected((current) => {
      const next = new Set(current);
      if (next.has(id)) next.delete(id);
      else next.add(id);
      return next;
    });
  const allSelected = selectedIds.length === items.length;

  async function goToCheckout() {
    setCheckoutError(null);
    setGoingToCheckout(true);
    try {
      // Chốt danh sách chọn ở backend (checkout đọc từ đây), rồi mở trang thanh toán
      await api.POST("/api/Cart/select", { body: { cartItemIds: selectedIds, implementations: [] } });
      router.push("/checkout");
    } catch (error) {
      setCheckoutError(errorMessage(error));
      setGoingToCheckout(false);
    }
  }

  return (
    <div className="grid grid-cols-1 gap-8 lg:grid-cols-[1fr_360px]">
      <section aria-label="Sản phẩm trong giỏ" className="space-y-4">
        <label className="flex items-center gap-3 text-sm font-medium">
          <input
            type="checkbox"
            className="size-4 accent-[var(--ink)]"
            checked={allSelected}
            onChange={() => setDeselected(allSelected ? new Set(items.map((item) => item.cartItemID)) : new Set())}
          />
          Chọn tất cả ({items.length})
        </label>
        {mutationError ? <Alert tone="danger" title={errorMessage(mutationError)} /> : null}
        <ul className="divide-y divide-border rounded-2xl border border-border bg-card">
          {items.map((item) => (
            <CartRow
              key={item.cartItemID}
              item={item}
              selected={!deselected.has(item.cartItemID)}
              onToggle={() => toggle(item.cartItemID)}
              onQuantity={(quantity) => updateQuantity.mutate({ cartItemId: item.cartItemID, quantity })}
              onRemove={() => removeItem.mutate(item.cartItemID)}
              busy={
                (updateQuantity.isPending && updateQuantity.variables?.cartItemId === item.cartItemID) ||
                (removeItem.isPending && removeItem.variables === item.cartItemID)
              }
            />
          ))}
        </ul>
      </section>

      <aside className="space-y-4 lg:sticky lg:top-32 lg:self-start">
        <div className="space-y-4 rounded-2xl bg-ink p-6 text-ink-foreground">
          <p className="display text-2xl">Tóm tắt</p>
          <dl className="space-y-2 text-sm">
            <SummaryRow label={`Tạm tính (${selectedIds.length} sản phẩm)`} value={formatMoney(selectedSubtotal)} />
            {discount > 0 ? <SummaryRow label="Khuyến mại" value={`− ${formatMoney(discount)}`} accent /> : null}
            <SummaryRow label="Phí vận chuyển" value="Tính ở bước thanh toán" muted />
          </dl>
          <div className="flex items-baseline justify-between border-t border-ink-foreground/15 pt-4">
            <span className="text-sm">Tổng</span>
            <span className="display text-3xl tabular-nums">
              {formatMoney(Math.max(0, selectedSubtotal - discount))}
            </span>
          </div>
          <Button
            variant="accent"
            size="lg"
            className="w-full"
            disabled={selectedIds.length === 0}
            loading={goingToCheckout}
            onClick={goToCheckout}
          >
            Thanh toán <ArrowRight />
          </Button>
          {checkoutError ? <p className="text-sm text-accent">{checkoutError}</p> : null}
        </div>
        <Link href="/products" className="block text-center text-sm font-semibold underline-offset-4 hover:underline">
          Tiếp tục mua sắm
        </Link>
      </aside>
    </div>
  );
}

function CartRow({
  item,
  selected,
  busy,
  onToggle,
  onQuantity,
  onRemove,
}: {
  item: CartItem;
  selected: boolean;
  busy: boolean;
  onToggle: () => void;
  onQuantity: (quantity: number) => void;
  onRemove: () => void;
}) {
  const options = [...item.options.map((option) => `${option.optionName}: ${option.optionValue}`), ...item.modifiers];
  return (
    <li className="flex gap-4 p-4" aria-busy={busy}>
      <input
        type="checkbox"
        className="mt-8 size-4 shrink-0 accent-[var(--ink)]"
        checked={selected}
        onChange={onToggle}
        aria-label={`Chọn ${item.productName}`}
      />
      <Link href={`/products/${item.productID}`} className="shrink-0 overflow-hidden rounded-xl">
        <ProductImage src={item.imageUrl} alt={item.productName} sizes="96px" className="size-20 sm:size-24" />
      </Link>
      <div className="flex min-w-0 flex-1 flex-col gap-2 sm:flex-row sm:items-start sm:justify-between">
        <div className="min-w-0 space-y-1">
          <Link href={`/products/${item.productID}`} className="line-clamp-2 font-semibold hover:underline">
            {item.productName}
          </Link>
          {options.length > 0 ? <p className="text-xs text-muted-foreground">{options.join(" · ")}</p> : null}
          <p className="text-sm tabular-nums text-muted-foreground">{formatMoney(item.price)}</p>
          <CartItemAddOns item={item} />
        </div>
        <div className="flex items-center gap-3 sm:flex-col sm:items-end">
          <QuantityStepper value={item.quantity} onChange={onQuantity} disabled={busy} size="sm" />
          <p className="font-bold tabular-nums">{formatMoney(item.subtotal + item.addOnAmount)}</p>
          <button
            type="button"
            onClick={onRemove}
            disabled={busy}
            className="ml-auto flex items-center gap-1 text-xs text-muted-foreground hover:text-danger sm:ml-0"
          >
            <Trash2 className="size-3.5" /> Xóa
          </button>
        </div>
      </div>
    </li>
  );
}

export function SummaryRow({
  label,
  value,
  accent,
  muted,
}: {
  label: string;
  value: string;
  accent?: boolean;
  muted?: boolean;
}) {
  return (
    <div className="flex justify-between gap-4">
      <dt className="text-ink-foreground/70">{label}</dt>
      <dd
        className={
          accent ? "font-semibold text-accent" : muted ? "text-ink-foreground/50" : "font-semibold tabular-nums"
        }
      >
        {value}
      </dd>
    </div>
  );
}

function CartSkeleton() {
  return (
    <div className="grid grid-cols-1 gap-8 lg:grid-cols-[1fr_360px]">
      <div className="space-y-3">
        {Array.from({ length: 3 }, (_, index) => (
          <Skeleton key={index} className="h-28" />
        ))}
      </div>
      <Skeleton className="h-64" />
    </div>
  );
}
