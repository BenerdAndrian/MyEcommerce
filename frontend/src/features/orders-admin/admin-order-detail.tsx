"use client";

import { ArrowLeft, User } from "lucide-react";
import Link from "next/link";
import { Money, PageHeader, StatusBadge } from "@/components/common/data-display";
import { Button } from "@/components/ui/button";
import { Card, CardContent, CardHeader, CardTitle } from "@/components/ui/card";
import { Alert, Badge, Skeleton } from "@/components/ui/feedback";
import { ProductImage } from "@/features/catalog/product-image";
import {
  CANCEL_REQUEST_STATUS,
  ORDER_STATUS,
  OrderStatus,
  SHIPMENT_EVENT_LABELS,
  carrierStatusText,
  trackingIsLive,
} from "@/features/orders/order-status";
import { useOrderTracking } from "@/features/orders/orders-api";
import { PAYMENT_STATUS } from "@/features/orders/payment-status";
import { RefundCards } from "@/features/refunds-admin/refund-review";
import { useAdminRefunds } from "@/features/refunds-admin/refunds-api";
import { errorMessage } from "@/lib/api/errors";
import { formatDateTime } from "@/lib/format";
import {
  useAdminOrder,
  useCancelRequests,
  useConfirmOrder,
  useOrderAudit,
  type AdminOrderDetail,
} from "./admin-orders-api";
import { auditFieldLabel, auditValueText } from "./audit-labels";
import { LiveIndicator } from "@/components/common/live-indicator";

// Chi tiết đơn (Admin): người nhận, hàng, tiền, thanh toán, vận chuyển + hành trình, yêu cầu hủy, lịch sử thay đổi.
// Admin chỉ xác nhận đơn đang chờ; đóng gói / giao do kho làm, hủy sau xác nhận đi qua yêu cầu hủy của khách.
export function AdminOrderDetailView({ orderId }: { orderId: number }) {
  const order = useAdminOrder(orderId);
  const confirm = useConfirmOrder();

  if (order.isPending) return <Skeleton className="h-96" />;
  if (order.isError) return <Alert tone="danger" title={errorMessage(order.error)} />;

  const data = order.data;
  return (
    <div className="space-y-6">
      <Button asChild variant="link" className="px-0">
        <Link href="/admin/orders">
          <ArrowLeft /> Danh sách đơn
        </Link>
      </Button>
      <PageHeader
        title={`Đơn #${data.orderID}`}
        description={`Đặt lúc ${formatDateTime(data.createdAt)}${data.salesChannel === 1 ? " · tại cửa hàng" : ""}`}
        actions={
          <>
            <StatusBadge value={data.orderFulfillmentStatus} map={ORDER_STATUS} />
            <StatusBadge value={data.paymentState} map={PAYMENT_STATUS} />
          </>
        }
      />
      {confirm.isError ? <Alert tone="danger" title={errorMessage(confirm.error)} /> : null}
      {data.orderFulfillmentStatus === OrderStatus.PendingConfirmation ? (
        <Alert tone="warning" title="Đơn đang chờ xác nhận">
          <Button className="mt-2" size="sm" loading={confirm.isPending} onClick={() => confirm.mutate(data.orderID)}>
            Xác nhận đơn
          </Button>
        </Alert>
      ) : null}

      <div className="grid grid-cols-1 gap-6 lg:grid-cols-[2fr_1fr]">
        <ItemsCard order={data} />
        <div className="space-y-6">
          <ReceiverCard order={data} />
          <PaymentCard order={data} />
        </div>
      </div>
      <ShippingCard order={data} />
      <CancelRequestsCard orderId={data.orderID} />
      <OrderRefundsCard orderId={data.orderID} />
      <AuditCard orderId={data.orderID} />
    </div>
  );
}

function ItemsCard({ order }: { order: AdminOrderDetail }) {
  const rows: [string, number][] = [
    ["Tạm tính", order.subTotal],
    ["Phí vận chuyển", order.shippingFee],
    ...(order.addOnAmount > 0 ? ([["Dịch vụ kèm theo", order.addOnAmount]] as [string, number][]) : []),
    ...(order.discountAmount > 0 ? ([["Giảm giá", -order.discountAmount]] as [string, number][]) : []),
    ...(order.loyaltyDiscountAmount > 0 ? ([["Điểm thưởng", -order.loyaltyDiscountAmount]] as [string, number][]) : []),
  ];
  return (
    <Card>
      <CardHeader>
        <CardTitle>Sản phẩm</CardTitle>
      </CardHeader>
      <CardContent className="space-y-4">
        <ul className="divide-y divide-border">
          {order.orderItems.map((item) => (
            <li key={item.orderItemID} className="flex gap-3 py-3">
              <ProductImage
                src={item.imageUrl}
                alt={item.productName}
                sizes="56px"
                className="size-14 shrink-0 rounded-lg"
              />
              <div className="min-w-0 flex-1">
                <Link href={`/admin/products/${item.productId}`} className="font-medium hover:underline">
                  {item.productName}
                </Link>
                <p className="text-xs text-muted-foreground">
                  {item.sku}
                  {item.optionValues?.length ? ` · ${item.optionValues.map((value) => value.value).join(" / ")}` : ""}
                </p>
                {item.isGift ? <Badge tone="accent">Quà tặng</Badge> : null}
              </div>
              <div className="text-right text-sm">
                <p>
                  <Money amount={item.unitPrice} currency={order.currency} /> × {item.quantity}
                </p>
                <p className="font-medium">
                  <Money amount={item.totalPrice} currency={order.currency} />
                </p>
              </div>
            </li>
          ))}
        </ul>
        <dl className="space-y-1 border-t border-border pt-3 text-sm">
          {rows.map(([label, amount]) => (
            <div key={label} className="flex justify-between">
              <dt className="text-muted-foreground">{label}</dt>
              <dd>
                <Money amount={amount} currency={order.currency} />
              </dd>
            </div>
          ))}
          <div className="flex justify-between text-base font-semibold">
            <dt>Tổng cộng</dt>
            <dd>
              <Money amount={order.totalAmount} currency={order.currency} />
            </dd>
          </div>
        </dl>
      </CardContent>
    </Card>
  );
}

function ReceiverCard({ order }: { order: AdminOrderDetail }) {
  return (
    <Card>
      <CardHeader>
        <CardTitle>Giao tới</CardTitle>
      </CardHeader>
      <CardContent className="space-y-2 text-sm">
        <p className="font-medium">{order.receiverName}</p>
        <p>{order.receiverPhone}</p>
        <p className="text-muted-foreground">{order.shippingAddress}</p>
        {order.customerNote ? <p className="rounded-lg bg-muted p-2">Ghi chú: {order.customerNote}</p> : null}
        <Button asChild variant="outline" size="sm">
          <Link href={`/admin/users/${order.userId}`}>
            <User /> Tài khoản khách
          </Link>
        </Button>
      </CardContent>
    </Card>
  );
}

function PaymentCard({ order }: { order: AdminOrderDetail }) {
  const payment = order.payment;
  return (
    <Card>
      <CardHeader>
        <CardTitle>Thanh toán</CardTitle>
      </CardHeader>
      <CardContent className="space-y-1 text-sm">
        {payment ? (
          <>
            <p className="font-medium">{payment.paymentMethodName}</p>
            <StatusBadge value={payment.status} map={PAYMENT_STATUS} />
            <p>
              Số tiền: <Money amount={payment.amount} currency={order.currency} />
            </p>
            {payment.paidAt ? <p className="text-muted-foreground">Trả lúc {formatDateTime(payment.paidAt)}</p> : null}
            {payment.isOnline && order.paymentExpiresAt && payment.status === 0 ? (
              <p className="text-muted-foreground">Hạn thanh toán {formatDateTime(order.paymentExpiresAt)}</p>
            ) : null}
          </>
        ) : (
          <p className="text-muted-foreground">Chưa có thông tin thanh toán.</p>
        )}
      </CardContent>
    </Card>
  );
}

function ShippingCard({ order }: { order: AdminOrderDetail }) {
  const tracking = useOrderTracking(order.orderID, order.shipments.length > 0);
  return (
    <Card>
      <CardHeader>
        <CardTitle className="flex items-center justify-between gap-3">
          Vận chuyển
          {tracking.isSuccess && trackingIsLive(tracking.data) && order.shipments.length > 0 ? (
            <LiveIndicator title="Hành trình tự cập nhật mỗi 60 giây" />
          ) : null}
        </CardTitle>
      </CardHeader>
      <CardContent className="space-y-4">
        {order.shipments.length === 0 ? <p className="text-sm text-muted-foreground">Chưa có kiện giao.</p> : null}
        <ul className="grid gap-3 md:grid-cols-2">
          {order.shipments.map((shipment) => (
            <li key={shipment.shipmentId} className="rounded-xl border border-border p-3 text-sm">
              <p className="font-medium">{shipment.warehouseName ?? "Kho"}</p>
              <p className="text-muted-foreground">
                {[shipment.shippingMethodName, shipment.carrier].filter(Boolean).join(" · ") || "—"}
              </p>
              <p>Vận đơn: {shipment.trackingCode ?? "chưa mua"}</p>
              <p className="text-muted-foreground">{shipment.parcelCount} kiện</p>
            </li>
          ))}
        </ul>
        {tracking.data && tracking.data.length > 0 ? (
          <ol className="space-y-2 border-l border-border pl-4 text-sm">
            {tracking.data.map((event) => (
              <li key={event.id}>
                <p className="font-medium">{SHIPMENT_EVENT_LABELS[event.status] ?? `Trạng thái ${event.status}`}</p>
                <p className="text-xs text-muted-foreground">
                  {formatDateTime(event.occuredAt)}
                  {event.description ? ` · ${carrierStatusText(event.description)}` : ""}
                </p>
              </li>
            ))}
          </ol>
        ) : null}
      </CardContent>
    </Card>
  );
}

// Khoản hoàn tiền của đơn: cùng thẻ + thao tác như màn Hoàn tiền
function OrderRefundsCard({ orderId }: { orderId: number }) {
  const refunds = useAdminRefunds({ orderId });
  if (!refunds.data || refunds.data.length === 0) return null;
  return (
    <section className="space-y-3">
      <h2 className="text-lg font-semibold">Hoàn tiền</h2>
      <RefundCards refunds={refunds.data} showOrder={false} />
    </section>
  );
}

function CancelRequestsCard({ orderId }: { orderId: number }) {
  const requests = useCancelRequests();
  const mine = (requests.data ?? []).filter((request) => request.orderId === orderId);
  if (mine.length === 0) return null;
  return (
    <Card>
      <CardHeader>
        <CardTitle>Yêu cầu hủy</CardTitle>
      </CardHeader>
      <CardContent className="space-y-2 text-sm">
        {mine.map((request) => (
          <div key={request.cancellationRequestId} className="flex flex-wrap items-center justify-between gap-2">
            <span>
              #{request.cancellationRequestId} · {formatDateTime(request.requestedAt)}
            </span>
            <StatusBadge value={request.cancellationRequestState} map={CANCEL_REQUEST_STATUS} />
          </div>
        ))}
        <Button asChild variant="outline" size="sm">
          <Link href="/admin/cancel-requests">Xử lý yêu cầu hủy</Link>
        </Button>
      </CardContent>
    </Card>
  );
}

function AuditCard({ orderId }: { orderId: number }) {
  const audit = useOrderAudit(orderId);
  return (
    <Card>
      <CardHeader>
        <CardTitle>Lịch sử thay đổi</CardTitle>
      </CardHeader>
      <CardContent>
        {audit.isError ? <Alert tone="danger" title={errorMessage(audit.error)} /> : null}
        {audit.data?.length === 0 ? (
          <p className="text-sm text-muted-foreground">Chưa có thay đổi nào được ghi.</p>
        ) : null}
        <ol className="space-y-2 text-sm">
          {(audit.data ?? []).map((entry) => (
            <li key={entry.id} className="rounded-lg bg-muted/50 p-2">
              <p>
                <span className="font-medium">{auditFieldLabel(entry.field)}</span>:{" "}
                {auditValueText(entry.field, entry.before)} → {auditValueText(entry.field, entry.after)}
              </p>
              <p className="text-xs text-muted-foreground">
                {formatDateTime(entry.createdAt)} · {entry.actorName ?? "Hệ thống"}
                {entry.reason ? ` · ${entry.reason}` : ""}
              </p>
            </li>
          ))}
        </ol>
      </CardContent>
    </Card>
  );
}
