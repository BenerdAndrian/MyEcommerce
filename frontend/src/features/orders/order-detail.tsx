"use client";

import { ArrowLeft, Check, PackageCheck, Truck } from "lucide-react";
import Link from "next/link";
import { useState } from "react";
import { StatusBadge } from "@/components/common/data-display";
import { Button } from "@/components/ui/button";
import { Alert, Skeleton } from "@/components/ui/feedback";
import { canRequestAfterSale } from "@/features/after-sales/after-sale-rules";
import { ProductImage } from "@/features/catalog/product-image";
import { OrderInvoice } from "@/features/invoices/order-invoice";
import { errorMessage } from "@/lib/api/errors";
import { cn } from "@/lib/cn";
import { formatDateTime, formatMoney } from "@/lib/format";
import { CancelRequestForm } from "./cancel-request-form";
import {
  CANCEL_REASONS,
  CANCEL_REQUEST_STATUS,
  ORDER_PROGRESS,
  ORDER_STATUS,
  orderActions,
  OrderStatus,
  progressStep,
  SHIPMENT_EVENT_LABELS,
  carrierStatusText,
  trackingIsLive,
} from "./order-status";
import { OrderRefunds } from "./order-refunds";
import { useMyCancelRequests, useMyOrder, useOrderAction, useOrderTracking, type OrderDetail } from "./orders-api";
import { PAYMENT_STATUS } from "./payment-status";
import { useOnNewTrackingEvent } from "./use-live-tracking";
import { LiveIndicator } from "@/components/common/live-indicator";

// Chi tiết đơn của khách: tiến trình, hành động được phép (theo order-status.ts), sản phẩm, giao hàng + hành trình,
// thanh toán, tiền. Mọi hành động gửi lên backend; backend từ chối thì hiện lý do.
export function OrderDetailView({ orderId }: { orderId: number }) {
  const order = useMyOrder(orderId);
  const cancelRequests = useMyCancelRequests();
  const hasShipments = (order.data?.shipments.length ?? 0) > 0;
  const tracking = useOrderTracking(orderId, hasShipments);
  // Hãng có mốc mới (webhook đổi trạng thái kiện) → tải lại đơn để trạng thái + nút (đã nhận / đổi trả) theo kịp
  useOnNewTrackingEvent(tracking.data?.[0]?.id, () => void order.refetch());
  const action = useOrderAction(orderId);
  const [showCancelForm, setShowCancelForm] = useState(false);

  if (order.isPending) return <Skeleton className="h-96" />;
  if (order.isError) return <Alert tone="danger" title={errorMessage(order.error)} />;

  const data = order.data;
  const cancelRequest = cancelRequests.data?.find((request) => request.orderId === orderId) ?? null;
  const actions = orderActions(
    {
      status: data.orderFulfillmentStatus,
      paymentStatus: data.paymentState,
      isOnlinePayment: data.payment?.isOnline ?? false,
      paymentExpiresAt: data.paymentExpiresAt,
      hasCancelRequest: cancelRequest !== null,
    },
    order.dataUpdatedAt,
  );

  return (
    <div className="space-y-6">
      <Link
        href="/account/orders"
        className="inline-flex items-center gap-1 text-sm text-muted-foreground hover:text-foreground"
      >
        <ArrowLeft className="size-4" /> Đơn hàng của tôi
      </Link>

      <header className="flex flex-wrap items-end justify-between gap-4">
        <div className="space-y-2">
          <p className="eyebrow">Đặt lúc {formatDateTime(data.createdAt)}</p>
          <h1 className="display text-4xl">Đơn #{data.orderID}</h1>
        </div>
        <div className="flex flex-wrap gap-2">
          <StatusBadge value={data.orderFulfillmentStatus} map={ORDER_STATUS} />
          <StatusBadge value={data.paymentState} map={PAYMENT_STATUS} />
        </div>
      </header>

      <Progress order={data} />

      {action.isError ? <Alert tone="danger" title={errorMessage(action.error)} /> : null}

      {cancelRequest ? (
        <Alert tone={cancelRequest.cancellationRequestState === 1 ? "danger" : "info"} title="Yêu cầu hủy đơn">
          <span className="flex flex-wrap items-center gap-2">
            <StatusBadge value={cancelRequest.cancellationRequestState} map={CANCEL_REQUEST_STATUS} />
            {CANCEL_REASONS.find((item) => item.value === cancelRequest.reason)?.label}
            {cancelRequest.rejectReason ? ` · Lý do từ chối: ${cancelRequest.rejectReason}` : ""}
          </span>
        </Alert>
      ) : null}

      <Actions
        actions={actions}
        busy={action.isPending}
        showCancelForm={showCancelForm}
        onShowCancelForm={setShowCancelForm}
        onCancelNow={() => {
          if (window.confirm("Hủy đơn hàng này?")) action.mutate({ kind: "cancelNow" });
        }}
        onRequestCancel={(input) =>
          action.mutate({ kind: "requestCancel", ...input }, { onSuccess: () => setShowCancelForm(false) })
        }
        onConfirmReceived={() => action.mutate({ kind: "confirmReceived" })}
        onRetryPayment={() => action.mutate({ kind: "retryPayment" })}
      />

      <div className="grid grid-cols-1 gap-6 lg:grid-cols-[1fr_340px]">
        <div className="space-y-6">
          <section className="space-y-3">
            <h2 className="text-lg font-semibold">Sản phẩm</h2>
            <ul className="divide-y divide-border rounded-2xl border border-border bg-card">
              {data.orderItems.map((item) => (
                <li key={item.orderItemID} className="flex gap-4 p-4">
                  <ProductImage
                    src={item.imageUrl}
                    alt={item.productName}
                    sizes="64px"
                    className="size-16 shrink-0 rounded-xl"
                  />
                  <div className="min-w-0 flex-1 space-y-1">
                    <Link href={`/products/${item.productId}`} className="line-clamp-2 font-semibold hover:underline">
                      {item.productName}
                    </Link>
                    <p className="text-xs text-muted-foreground">
                      {(item.optionValues ?? [])
                        .map((value) => `${value.productOptionName}: ${value.value}`)
                        .join(" · ")}
                      {item.isGift ? " · Quà tặng" : ""}
                    </p>
                    <p className="text-sm text-muted-foreground">
                      {formatMoney(item.unitPrice, data.currency)} × {item.quantity}
                    </p>
                    {canRequestAfterSale(data.orderFulfillmentStatus, item) ? (
                      <Link
                        href={`/account/orders/${data.orderID}/after-sale?item=${item.orderItemID}`}
                        className="inline-block text-sm font-semibold underline-offset-4 hover:underline"
                      >
                        Đổi / trả
                      </Link>
                    ) : null}
                  </div>
                  <p className="font-bold tabular-nums">{formatMoney(item.totalPrice, data.currency)}</p>
                </li>
              ))}
            </ul>
          </section>

          {hasShipments ? (
            <section className="space-y-3">
              <div className="flex items-center justify-between gap-3">
                <h2 className="text-lg font-semibold">Vận chuyển</h2>
                {tracking.isSuccess && trackingIsLive(tracking.data) ? (
                  <LiveIndicator title="Hành trình tự cập nhật mỗi 60 giây" />
                ) : null}
              </div>
              <div className="space-y-3 rounded-2xl border border-border bg-card p-5">
                {data.shipments.map((shipment) => (
                  <div key={shipment.shipmentId} className="flex flex-wrap items-center gap-2 text-sm">
                    <Truck className="size-4" />
                    <span className="font-semibold">
                      {shipment.carrier ?? shipment.shippingMethodName ?? "Giao hàng"}
                    </span>
                    {shipment.trackingCode ? (
                      <span className="text-muted-foreground">Mã vận đơn {shipment.trackingCode}</span>
                    ) : null}
                    <span className="text-muted-foreground">· {shipment.parcelCount} kiện</span>
                  </div>
                ))}
                {tracking.data && tracking.data.length > 0 ? (
                  <ol className="relative space-y-4 border-l-2 border-border pl-5 pt-2">
                    {tracking.data.map((event, index) => (
                      <li key={event.id} className="relative">
                        <span
                          className={cn(
                            "absolute -left-[27px] top-1 size-3 rounded-full ring-4 ring-card",
                            index === 0 ? "bg-accent outline outline-2 outline-ink" : "bg-border",
                          )}
                          aria-hidden
                        />
                        <p className="text-sm font-semibold">{SHIPMENT_EVENT_LABELS[event.status] ?? "Cập nhật"}</p>
                        {event.description ? (
                          <p className="text-sm text-muted-foreground">{carrierStatusText(event.description)}</p>
                        ) : null}
                        <p className="text-xs text-muted-foreground">{formatDateTime(event.occuredAt)}</p>
                      </li>
                    ))}
                  </ol>
                ) : (
                  <p className="text-sm text-muted-foreground">Chưa có cập nhật hành trình từ đơn vị vận chuyển.</p>
                )}
              </div>
            </section>
          ) : null}

          <OrderRefunds orderId={data.orderID} />
        </div>

        <aside className="space-y-4">
          <section className="space-y-2 rounded-2xl border border-border bg-card p-5 text-sm">
            <p className="eyebrow">Giao đến</p>
            <p className="font-semibold">
              {data.receiverName} · {data.receiverPhone}
            </p>
            <p className="text-muted-foreground">{data.shippingAddress}</p>
            {data.customerNote ? <p className="text-muted-foreground">Ghi chú: {data.customerNote}</p> : null}
            <Link
              href={`/account/chat?order=${data.orderID}`}
              className="inline-block pt-2 font-semibold underline-offset-4 hover:underline"
            >
              Chat với cửa hàng về đơn này
            </Link>
          </section>
          <section className="space-y-2 rounded-2xl bg-ink p-5 text-sm text-ink-foreground">
            <p className="eyebrow text-accent">Thanh toán</p>
            <Money label="Tạm tính" value={data.subTotal} currency={data.currency} />
            {data.addOnAmount > 0 ? (
              <Money label="Dịch vụ kèm theo" value={data.addOnAmount} currency={data.currency} />
            ) : null}
            <Money label="Phí vận chuyển" value={data.shippingFee} currency={data.currency} />
            {data.discountAmount > 0 ? (
              <Money label="Giảm giá" value={-data.discountAmount} currency={data.currency} />
            ) : null}
            {data.loyaltyDiscountAmount > 0 ? (
              <Money label="Điểm thưởng" value={-data.loyaltyDiscountAmount} currency={data.currency} />
            ) : null}
            {(data.codFeeAmount ?? 0) > 0 ? (
              <Money label="Phí thu hộ" value={data.codFeeAmount!} currency={data.currency} />
            ) : null}
            <div className="flex items-baseline justify-between border-t border-ink-foreground/15 pt-3">
              <span>Tổng</span>
              <span className="display text-2xl tabular-nums">{formatMoney(data.totalAmount, data.currency)}</span>
            </div>
            <p className="text-ink-foreground/60">
              {data.payment?.paymentMethodName ?? "—"}
              {data.payment?.paidAt ? ` · trả lúc ${formatDateTime(data.payment.paidAt)}` : ""}
            </p>
          </section>
          <OrderInvoice orderId={data.orderID} cancelled={data.orderFulfillmentStatus === OrderStatus.Cancelled} />
        </aside>
      </div>
    </div>
  );
}

function Progress({ order }: { order: OrderDetail }) {
  const current = progressStep(order.orderFulfillmentStatus);
  if (current < 0) return null;
  return (
    <ol className="grid grid-cols-5 gap-2" aria-label="Tiến trình đơn hàng">
      {ORDER_PROGRESS.map((step, index) => {
        const done = index <= current;
        return (
          <li key={step.label} className="space-y-2" aria-current={index === current ? "step" : undefined}>
            <div className={cn("h-1.5 rounded-full", done ? "bg-ink" : "bg-border")} />
            <p className={cn("flex items-center gap-1 text-xs", done ? "font-semibold" : "text-muted-foreground")}>
              {done ? <Check className="size-3" /> : null}
              {step.label}
            </p>
          </li>
        );
      })}
    </ol>
  );
}

function Actions({
  actions,
  busy,
  showCancelForm,
  onShowCancelForm,
  onCancelNow,
  onRequestCancel,
  onConfirmReceived,
  onRetryPayment,
}: {
  actions: ReturnType<typeof orderActions>;
  busy: boolean;
  showCancelForm: boolean;
  onShowCancelForm: (show: boolean) => void;
  onCancelNow: () => void;
  onRequestCancel: (input: { reason: number; content?: string }) => void;
  onConfirmReceived: () => void;
  onRetryPayment: () => void;
}) {
  if (!Object.values(actions).some(Boolean)) return null;
  return (
    <div className="space-y-3">
      <div className="flex flex-wrap gap-2">
        {actions.retryPayment ? (
          <Button variant="accent" loading={busy} onClick={onRetryPayment}>
            Thanh toán ngay
          </Button>
        ) : null}
        {actions.confirmReceived ? (
          <Button loading={busy} onClick={onConfirmReceived}>
            <PackageCheck /> Đã nhận được hàng
          </Button>
        ) : null}
        {actions.cancelNow ? (
          <Button variant="outline" loading={busy} onClick={onCancelNow}>
            Hủy đơn
          </Button>
        ) : null}
        {actions.requestCancel && !showCancelForm ? (
          <Button variant="outline" onClick={() => onShowCancelForm(true)}>
            Yêu cầu hủy đơn
          </Button>
        ) : null}
      </div>
      {actions.requestCancel && showCancelForm ? (
        <CancelRequestForm busy={busy} onSubmit={onRequestCancel} onCancel={() => onShowCancelForm(false)} />
      ) : null}
    </div>
  );
}

function Money({ label, value, currency }: { label: string; value: number; currency: string }) {
  return (
    <div className="flex justify-between gap-4">
      <span className="text-ink-foreground/70">{label}</span>
      <span className={cn("font-semibold tabular-nums", value < 0 && "text-accent")}>
        {value < 0 ? `− ${formatMoney(-value, currency)}` : formatMoney(value, currency)}
      </span>
    </div>
  );
}
