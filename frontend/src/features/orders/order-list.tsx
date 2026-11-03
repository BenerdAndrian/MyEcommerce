"use client";

import { ChevronRight, Package } from "lucide-react";
import Link from "next/link";
import { useState } from "react";
import { EmptyState, StatusBadge } from "@/components/common/data-display";
import { Button } from "@/components/ui/button";
import { Alert, Skeleton } from "@/components/ui/feedback";
import { ProductImage } from "@/features/catalog/product-image";
import { errorMessage } from "@/lib/api/errors";
import { cn } from "@/lib/cn";
import { formatDateTime, formatMoney } from "@/lib/format";
import { ORDER_STATUS, OrderStatus, type OrderStatusValue } from "./order-status";
import { useMyOrders, type OrderSummary } from "./orders-api";
import { PAYMENT_STATUS, PaymentStatus } from "./payment-status";

// Nhóm lọc nhanh theo trạng thái đơn (tab)
const TABS: { key: string; label: string; match: (order: OrderSummary) => boolean }[] = [
  { key: "all", label: "Tất cả", match: () => true },
  {
    key: "pending",
    label: "Chờ xử lý",
    match: (order) =>
      ([OrderStatus.PendingConfirmation, OrderStatus.Confirmed] as OrderStatusValue[]).includes(
        order.orderFulfillmentStatus,
      ),
  },
  {
    key: "shipping",
    label: "Đang giao",
    match: (order) =>
      (
        [
          OrderStatus.Packing,
          OrderStatus.PackingConfirmed,
          OrderStatus.LabelPurchased,
          OrderStatus.InTransit,
          OrderStatus.OutForDelivery,
          OrderStatus.PartiallyDelivered,
          OrderStatus.DeliveryFailed,
        ] as OrderStatusValue[]
      ).includes(order.orderFulfillmentStatus),
  },
  {
    key: "done",
    label: "Đã giao",
    match: (order) =>
      ([OrderStatus.Delivered, OrderStatus.CustomerReceived, OrderStatus.Completed] as OrderStatusValue[]).includes(
        order.orderFulfillmentStatus,
      ),
  },
  {
    key: "cancelled",
    label: "Đã hủy / trả",
    match: (order) =>
      (
        [
          OrderStatus.Cancelled,
          OrderStatus.PartiallyCancelled,
          OrderStatus.Returned,
          OrderStatus.PartiallyReturned,
        ] as OrderStatusValue[]
      ).includes(order.orderFulfillmentStatus),
  },
];

// Danh sách đơn của tôi: lọc theo nhóm trạng thái, mỗi đơn hiện ảnh vài sản phẩm, tổng tiền, trạng thái đơn + thanh toán
export function OrderList() {
  const orders = useMyOrders();
  const [tab, setTab] = useState("all");

  if (orders.isPending) return <ListSkeleton />;
  if (orders.isError) return <Alert tone="danger" title={errorMessage(orders.error)} />;

  const current = TABS.find((item) => item.key === tab) ?? TABS[0];
  const visible = orders.data.filter(current.match);

  return (
    <div className="space-y-6">
      <div className="flex gap-2 overflow-x-auto [scrollbar-width:none]" role="tablist" aria-label="Lọc đơn hàng">
        {TABS.map((item) => {
          const count = orders.data.filter(item.match).length;
          return (
            <button
              key={item.key}
              type="button"
              role="tab"
              aria-selected={tab === item.key}
              onClick={() => setTab(item.key)}
              className={cn(
                "shrink-0 rounded-full px-4 py-2 text-sm font-medium",
                tab === item.key ? "bg-ink text-ink-foreground" : "bg-muted hover:bg-secondary",
              )}
            >
              {item.label} {count > 0 ? <span className="opacity-60">({count})</span> : null}
            </button>
          );
        })}
      </div>

      {visible.length === 0 ? (
        <EmptyState
          icon={Package}
          title={orders.data.length === 0 ? "Bạn chưa có đơn hàng nào" : "Không có đơn ở mục này"}
          action={
            orders.data.length === 0 ? (
              <Button asChild>
                <Link href="/products">Bắt đầu mua sắm</Link>
              </Button>
            ) : undefined
          }
        />
      ) : (
        <ul className="space-y-3">
          {visible.map((order) => (
            <li key={order.orderID}>
              <OrderRow order={order} />
            </li>
          ))}
        </ul>
      )}
    </div>
  );
}

function OrderRow({ order }: { order: OrderSummary }) {
  const items = order.orderItems.filter((item) => !item.isGift);
  const unpaidOnline =
    order.orderFulfillmentStatus === OrderStatus.PendingConfirmation && order.paymentState === PaymentStatus.Pending;
  return (
    <Link
      href={`/account/orders/${order.orderID}`}
      className="group flex flex-col gap-4 rounded-2xl border border-border bg-card p-5 transition-colors hover:border-foreground/40 sm:flex-row sm:items-center"
    >
      <div className="flex -space-x-3">
        {items.slice(0, 3).map((item) => (
          <ProductImage
            key={item.orderItemID}
            src={item.imageUrl}
            alt={item.productName}
            sizes="56px"
            className="size-14 rounded-xl border-2 border-card"
          />
        ))}
      </div>
      <div className="min-w-0 flex-1 space-y-1">
        <div className="flex flex-wrap items-center gap-2">
          <span className="font-semibold">Đơn #{order.orderID}</span>
          <StatusBadge value={order.orderFulfillmentStatus} map={ORDER_STATUS} />
          {order.paymentState !== PaymentStatus.Paid ? (
            <StatusBadge value={order.paymentState} map={PAYMENT_STATUS} />
          ) : null}
        </div>
        <p className="line-clamp-1 text-sm text-muted-foreground">
          {items.map((item) => `${item.productName} × ${item.quantity}`).join(", ")}
        </p>
        <p className="text-xs text-muted-foreground">
          Đặt lúc {formatDateTime(order.createdAt)}
          {unpaidOnline && order.paymentExpiresAt
            ? ` · thanh toán trước ${formatDateTime(order.paymentExpiresAt)}`
            : ""}
        </p>
      </div>
      <div className="flex items-center justify-between gap-3 sm:flex-col sm:items-end">
        <span className="font-bold tabular-nums">{formatMoney(order.totalAmount, order.currency)}</span>
        <span className="flex items-center gap-1 text-xs font-semibold text-muted-foreground group-hover:text-foreground">
          Chi tiết <ChevronRight className="size-3.5" />
        </span>
      </div>
    </Link>
  );
}

function ListSkeleton() {
  return (
    <div className="space-y-3">
      {Array.from({ length: 3 }, (_, index) => (
        <Skeleton key={index} className="h-28" />
      ))}
    </div>
  );
}
