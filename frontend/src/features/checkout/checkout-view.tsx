"use client";

import { useMutation, useQueryClient } from "@tanstack/react-query";
import { Gift, Truck, Warehouse } from "lucide-react";
import Link from "next/link";
import { useRouter, useSearchParams } from "next/navigation";
import { useEffect, useState } from "react";
import { EmptyState } from "@/components/common/data-display";
import { Button } from "@/components/ui/button";
import { Alert, Badge, Skeleton } from "@/components/ui/feedback";
import { Input, Textarea } from "@/components/ui/input";
import { useAddresses } from "@/features/account/address-api";
import { AddressPicker } from "@/features/account/address-picker";
import { ProductImage } from "@/features/catalog/product-image";
import { errorMessage } from "@/lib/api/errors";
import { cn } from "@/lib/cn";
import { formatDate, formatMoney } from "@/lib/format";
import {
  checkoutKey,
  createBuyNowCheckout,
  createCheckoutFromCart,
  useCheckoutChange,
  useCheckoutSession,
} from "./checkout-api";
import { parseBuyNow } from "./buy-now";
import { InsuranceToggle, LoyaltyBox, VoucherPicker } from "./checkout-extras";
import { GiftList } from "./gift-list";
import { OrderSummary } from "./order-summary";
import { PlaceOrderButton } from "./place-order-button";
import { SHIPPING_METHOD_LABELS, type CheckoutItem, type CheckoutSession } from "./types";

// Trang thanh toán. Luồng: chưa có địa chỉ → thêm địa chỉ; có địa chỉ → tạo phiên từ giỏ, hoặc phiên "mua ngay"
// khi URL có ?buyNow=<biến thể>&quantity=<n> (mã phiên ghi lên URL để tải lại trang không mất);
// mọi lựa chọn gửi lên backend, giá luôn là số backend tính lại.
export function CheckoutView() {
  // Next giữ trạng thái của trang đã xem; đổi yêu cầu (giỏ ↔ mua ngay, phiên khác) → dựng lại từ đầu
  // để không kẹt ở kết quả tạo phiên của lần trước
  const searchParams = useSearchParams();
  return <CheckoutFlow key={searchParams.toString()} />;
}

function CheckoutFlow() {
  const router = useRouter();
  const searchParams = useSearchParams();
  const queryClient = useQueryClient();
  const sessionId = searchParams.get("session");
  const addresses = useAddresses();
  const session = useCheckoutSession(sessionId);
  const buyNow = parseBuyNow(searchParams);

  const create = useMutation({
    mutationFn: () => (buyNow ? createBuyNowCheckout(buyNow) : createCheckoutFromCart()),
    onSuccess: (created) => {
      queryClient.setQueryData(checkoutKey(created.checkoutSessionId), created);
      router.replace(`/checkout?session=${created.checkoutSessionId}`);
    },
  });

  // Có địa chỉ mà chưa có phiên → tạo phiên một lần
  const hasAddress = (addresses.data?.length ?? 0) > 0;
  const shouldCreate = !sessionId && hasAddress && create.isIdle;
  useEffect(() => {
    if (shouldCreate) create.mutate();
  }, [shouldCreate, create]);

  if (addresses.isPending || create.isPending || (sessionId && session.isPending)) return <CheckoutSkeleton />;

  if (create.isError) {
    return (
      <EmptyState
        title="Chưa thể thanh toán"
        description={errorMessage(create.error)}
        action={
          <Button asChild>
            <Link href="/cart">Về giỏ hàng</Link>
          </Button>
        }
      />
    );
  }

  if (!sessionId) {
    // Chưa có địa chỉ nào: thêm địa chỉ trước, lưu xong tạo phiên
    return (
      <Section step={1} title="Địa chỉ giao hàng">
        <AddressPicker selectedId={null} onSelect={() => create.mutate()} />
      </Section>
    );
  }

  if (session.isError || !session.data) {
    return (
      <EmptyState
        title="Phiên thanh toán đã hết hạn"
        description="Phiên thanh toán chỉ giữ trong 30 phút. Tạo lại để cập nhật giá và phí vận chuyển mới nhất."
        action={<Button onClick={() => create.mutate()}>Tạo lại phiên thanh toán</Button>}
      />
    );
  }

  return <CheckoutForm session={session.data} />;
}

function CheckoutForm({ session }: { session: CheckoutSession }) {
  const change = useCheckoutChange(session.checkoutSessionId);
  const busy = change.isPending;
  // Lỗi mã giảm giá hiện ngay dưới ô nhập mã; lỗi khác hiện đầu trang
  const couponChange = change.variables?.kind === "applyCoupon" || change.variables?.kind === "removeCoupon";
  const changeError = change.isError ? errorMessage(change.error) : null;

  return (
    <div className="grid grid-cols-1 gap-8 lg:grid-cols-[1fr_380px]">
      <div className="space-y-6">
        {changeError && !couponChange ? <Alert tone="danger" title={changeError} /> : null}

        <Section step={1} title="Địa chỉ giao hàng">
          <AddressPicker
            selectedId={session.userAddress?.addressID ?? null}
            disabled={busy}
            onSelect={(address) => change.mutate({ kind: "address", addressId: address.addressID })}
          />
        </Section>

        <Section step={2} title="Sản phẩm và cách giao">
          {session.deliveryUnavailableReason ? (
            <Alert tone="warning" title={session.deliveryUnavailableReason} />
          ) : null}
          <ul className="divide-y divide-border rounded-2xl border border-border bg-card">
            {session.checkoutItems.map((item) => {
              const shipping = session.shipments.find((entry) => entry.productVariantId === item.productVariantId);
              return (
                <li key={item.lineId} className="space-y-4 p-4">
                  <div className="flex gap-4">
                    <ProductImage
                      src={item.primaryProductImage}
                      alt={item.productName}
                      sizes="64px"
                      className="size-16 shrink-0 rounded-xl"
                    />
                    <div className="min-w-0 flex-1 space-y-1">
                      <p className="line-clamp-2 font-semibold">{item.productName}</p>
                      <p className="text-xs text-muted-foreground">
                        {item.optionValues.map((value) => `${value.optionName}: ${value.optionValueName}`).join(" · ")}
                      </p>
                      <p className="text-sm text-muted-foreground">
                        {formatMoney(item.unitPrice)} × {item.quantity}
                      </p>
                      <LineDetails item={item} shipping={shipping} />
                    </div>
                    <div className="shrink-0 text-right">
                      <p className="font-bold tabular-nums">{formatMoney(item.subTotal + item.addOnAmount)}</p>
                      {(item.discountAmount ?? 0) > 0 ? (
                        <p className="text-xs font-semibold tabular-nums text-success">
                          − {formatMoney(item.discountAmount ?? 0)}
                        </p>
                      ) : null}
                    </div>
                  </div>
                  <GiftList gifts={item.checkoutItemGifted ?? []} compact />
                  {shipping && shipping.shippingMethods.length > 0 ? (
                    <div
                      className="flex flex-wrap gap-2"
                      role="radiogroup"
                      aria-label={`Cách giao ${item.productName}`}
                    >
                      {shipping.shippingMethods.map((option) => (
                        <button
                          key={option.method}
                          type="button"
                          role="radio"
                          aria-checked={option.isSelected}
                          disabled={busy}
                          onClick={() =>
                            !option.isSelected &&
                            change.mutate({
                              kind: "shipping",
                              productVariantId: item.productVariantId,
                              method: option.method,
                            })
                          }
                          className={cn(
                            "flex items-center gap-3 rounded-xl border-2 px-3 py-2 text-left text-xs",
                            option.isSelected ? "border-ink bg-accent/15" : "border-border hover:border-foreground/40",
                          )}
                        >
                          <Truck className="size-4 shrink-0" />
                          <span>
                            <span className="block font-semibold">
                              {SHIPPING_METHOD_LABELS[option.method] ?? "Giao hàng"} ·{" "}
                              {formatMoney(option.totalPromotionAppliedShippingFee, option.currency)}
                            </span>
                            <span className="text-muted-foreground">
                              {option.deliveryDate
                                ? `Dự kiến ${formatDate(option.deliveryDate)}`
                                : option.maxDeliveryDays
                                  ? `Khoảng ${option.maxDeliveryDays} ngày`
                                  : ""}
                            </span>
                          </span>
                        </button>
                      ))}
                    </div>
                  ) : null}
                </li>
              );
            })}
          </ul>
          {(session.orderGifted ?? []).length > 0 ? (
            <div className="space-y-2 rounded-2xl border border-border bg-card p-4">
              <p className="flex items-center gap-2 text-sm font-semibold">
                <Gift className="size-4 text-success" /> Quà tặng cho đơn hàng
              </p>
              <GiftList gifts={session.orderGifted} />
            </div>
          ) : null}
          <InsuranceToggle
            selected={session.shippingInsuranceSelected}
            insuredValue={session.insuredValue}
            busy={busy}
            onChange={(enabled) => change.mutate({ kind: "insurance", enabled })}
          />
        </Section>

        <Section step={3} title="Thanh toán">
          <div className="grid gap-2 sm:grid-cols-2" role="radiogroup" aria-label="Phương thức thanh toán">
            {session.paymentMethods.map((method) => {
              const selected = method.paymentMethodId === session.paymentMethodId;
              return (
                <button
                  key={method.paymentMethodId}
                  type="button"
                  role="radio"
                  aria-checked={selected}
                  disabled={busy || !method.isAvailable}
                  onClick={() =>
                    !selected && change.mutate({ kind: "payment", paymentMethodId: method.paymentMethodId })
                  }
                  className={cn(
                    "flex items-center justify-between gap-3 rounded-2xl border-2 p-4 text-left text-sm",
                    selected ? "border-ink bg-accent/15" : "border-border bg-card hover:border-foreground/40",
                    !method.isAvailable && "cursor-not-allowed opacity-50",
                  )}
                >
                  <span className="space-y-1">
                    <span className="block font-semibold">{method.name}</span>
                    {/* COD: vì sao không dùng được (vượt hạn mức, kiện đi hãng không thu hộ…) */}
                    {!method.isAvailable && method.unavailableReason ? (
                      <span className="block text-xs font-normal text-muted-foreground">{method.unavailableReason}</span>
                    ) : null}
                  </span>
                  {!method.isAvailable ? (
                    <Badge>{method.unavailableReason ? "Không dùng được" : "Chưa hỗ trợ"}</Badge>
                  ) : method.isOnline ? (
                    <Badge tone="info">Trực tuyến</Badge>
                  ) : method.isCod ? (
                    <Badge tone="neutral">Trả khi nhận hàng</Badge>
                  ) : null}
                </button>
              );
            })}
          </div>
        </Section>

        <Section step={4} title="Ưu đãi và ghi chú">
          <VoucherPicker
            sessionId={session.checkoutSessionId}
            busy={busy}
            onApply={(voucherId) => change.mutateAsync({ kind: "applyVoucher", voucherId })}
            onRemove={(voucherId) => change.mutate({ kind: "removeVoucher", voucherId })}
          />
          <CouponBox
            busy={busy}
            promotions={session.promotions ?? []}
            error={couponChange ? changeError : null}
            onApply={(couponCode) => change.mutateAsync({ kind: "applyCoupon", couponCode })}
            onRemove={(couponCode) => change.mutate({ kind: "removeCoupon", couponCode })}
          />
          <LoyaltyBox
            sessionId={session.checkoutSessionId}
            pointsUsed={session.loyaltyPointsUsed}
            busy={busy}
            onApply={(points) => change.mutate({ kind: "loyalty", points })}
          />
          <NoteBox
            initial={session.customerNote ?? ""}
            busy={busy}
            onSave={(note) => change.mutate({ kind: "note", note })}
          />
        </Section>
      </div>

      <aside className="lg:sticky lg:top-32 lg:self-start">
        <OrderSummary session={session} action={<PlaceOrderButton session={session} />} />
      </aside>
    </div>
  );
}

// Chi tiết một dòng: dịch vụ kèm theo, khuyến mại, quà, gửi từ kho nào + kích thước hộp
// (phí vận chuyển phụ thuộc kho gửi và khối lượng / kích thước hộp, nên hiện để khách hiểu vì sao phí như vậy)
function LineDetails({
  item,
  shipping,
}: {
  item: CheckoutItem;
  shipping: CheckoutSession["shipments"][number] | undefined;
}) {
  const spec = item.packagingSpec;
  const shipments = shipping?.shipments ?? [];
  const origins = shipments.map(
    (shipment) => `${shipment.warehouseName}${shipments.length > 1 ? ` (${shipment.quantity})` : ""}`,
  );
  return (
    <ul className="space-y-0.5 pt-1 text-xs text-muted-foreground">
      {item.addOns.map((addOn) => (
        <li key={addOn.addOnId}>
          + {addOn.name}
          {addOn.choiceLabel ? `: ${addOn.choiceLabel}` : ""} · {formatMoney(addOn.amount)}
        </li>
      ))}
      {(item.promotions ?? []).map((promotion) => (
        <li key={promotion.promotionId} className="text-success">
          {promotion.promotionName}
        </li>
      ))}
      {origins.length > 0 ? (
        <li className="flex items-start gap-1">
          <Warehouse className="mt-0.5 size-3 shrink-0" />
          <span>
            Gửi từ {origins.join(", ")}
            {spec
              ? ` · hộp ${spec.length}×${spec.width}×${spec.height} cm, ${(spec.weight / 1000).toLocaleString("vi-VN")} kg/sản phẩm`
              : ""}
          </span>
        </li>
      ) : null}
    </ul>
  );
}

function Section({ step, title, children }: { step: number; title: string; children: React.ReactNode }) {
  return (
    <section className="space-y-4">
      <h2 className="flex items-center gap-3 text-lg font-semibold">
        <span className="flex size-7 items-center justify-center rounded-full bg-ink text-xs text-ink-foreground">
          {step}
        </span>
        {title}
      </h2>
      {children}
    </section>
  );
}

function CouponBox({
  busy,
  promotions,
  error,
  onApply,
  onRemove,
}: {
  busy: boolean;
  error: string | null;
  promotions: { promotionId: number; promotionName: string; promotionCode: string }[];
  onApply: (code: string) => Promise<unknown>;
  onRemove: (code: string) => void;
}) {
  const [code, setCode] = useState("");
  // Mã khách đã nhập trong trang này (để gỡ ra được)
  const [applied, setApplied] = useState<string[]>([]);

  return (
    <div className="space-y-3">
      <form
        className="flex gap-2"
        onSubmit={async (event) => {
          event.preventDefault();
          const value = code.trim().toUpperCase();
          if (!value) return;
          try {
            await onApply(value);
            setApplied((current) => [...new Set([...current, value])]);
            setCode("");
          } catch {
            // lỗi hiện ngay dưới ô nhập (prop error)
          }
        }}
      >
        <Input
          value={code}
          onChange={(event) => setCode(event.target.value)}
          placeholder="Nhập mã giảm giá"
          aria-label="Mã giảm giá"
          className="uppercase"
        />
        <Button type="submit" variant="outline" disabled={busy || !code.trim()}>
          Áp dụng
        </Button>
      </form>
      {error ? (
        <p role="alert" className="text-sm text-danger">
          {error}
        </p>
      ) : null}
      {applied.length > 0 || promotions.length > 0 ? (
        <div className="flex flex-wrap gap-2">
          {applied.map((value) => (
            <Badge key={value} tone="accent" className="gap-2">
              {value}
              <button
                type="button"
                aria-label={`Bỏ mã ${value}`}
                onClick={() => {
                  setApplied((current) => current.filter((item) => item !== value));
                  onRemove(value);
                }}
              >
                ×
              </button>
            </Badge>
          ))}
          {promotions.map((promotion) => (
            <Badge key={promotion.promotionId} tone="success">
              {promotion.promotionName}
            </Badge>
          ))}
        </div>
      ) : null}
    </div>
  );
}

function NoteBox({ initial, busy, onSave }: { initial: string; busy: boolean; onSave: (note: string) => void }) {
  const [note, setNote] = useState(initial);
  const dirty = note.trim() !== initial.trim();
  return (
    <div className="space-y-2">
      <Textarea
        value={note}
        maxLength={500}
        onChange={(event) => setNote(event.target.value)}
        placeholder="Ghi chú cho cửa hàng (không bắt buộc)"
        aria-label="Ghi chú đơn hàng"
      />
      {dirty ? (
        <Button type="button" variant="outline" size="sm" disabled={busy} onClick={() => onSave(note.trim())}>
          Lưu ghi chú
        </Button>
      ) : null}
    </div>
  );
}

function CheckoutSkeleton() {
  return (
    <div className="grid grid-cols-1 gap-8 lg:grid-cols-[1fr_380px]">
      <div className="space-y-4">
        <Skeleton className="h-32" />
        <Skeleton className="h-48" />
        <Skeleton className="h-24" />
      </div>
      <Skeleton className="h-72" />
    </div>
  );
}
