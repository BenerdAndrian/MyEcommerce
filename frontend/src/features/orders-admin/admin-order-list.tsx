"use client";

import { Search } from "lucide-react";
import Link from "next/link";
import { useRouter, useSearchParams } from "next/navigation";
import { useState } from "react";
import { StatusBadge } from "@/components/common/data-display";
import { DataTable, type Column } from "@/components/common/data-table";
import { Pagination } from "@/components/common/pagination";
import { Button } from "@/components/ui/button";
import { Alert, Badge } from "@/components/ui/feedback";
import { Input, Select } from "@/components/ui/input";
import { ORDER_STATUS, OrderStatus, type OrderStatusValue } from "@/features/orders/order-status";
import { PAYMENT_STATUS, type PaymentStatusValue } from "@/features/orders/payment-status";
import { errorMessage } from "@/lib/api/errors";
import { formatDateTime, formatMoney } from "@/lib/format";
import { adminOrdersHref, parseAdminOrderQuery, type AdminOrderQuery } from "./admin-order-filters";
import { useAdminOrders, useConfirmOrder, type AdminOrderSummary } from "./admin-orders-api";

// Danh sách đơn (Admin): tìm theo mã đơn / tên / SĐT người nhận, lọc trạng thái đơn + thanh toán + ngày đặt,
// xác nhận nhanh đơn đang chờ ngay trên dòng
export function AdminOrderList() {
  const router = useRouter();
  const query = parseAdminOrderQuery(useSearchParams());
  const orders = useAdminOrders(query);
  const confirm = useConfirmOrder();
  const [search, setSearch] = useState(query.search ?? "");
  const go = (patch: Partial<AdminOrderQuery>) => router.replace(adminOrdersHref(query, patch), { scroll: false });

  const columns: Column<AdminOrderSummary>[] = [
    {
      key: "order",
      header: "Đơn",
      cell: (order) => (
        <div className="min-w-32">
          <Link href={`/admin/orders/${order.orderID}`} className="font-medium hover:underline">
            #{order.orderID}
          </Link>
          <p className="text-xs text-muted-foreground">{formatDateTime(order.createdAt)}</p>
          {order.salesChannel === 1 ? <Badge>Tại cửa hàng</Badge> : null}
        </div>
      ),
    },
    {
      key: "receiver",
      header: "Người nhận",
      cell: (order) => (
        <div className="min-w-40">
          <p>{order.receiverName}</p>
          <p className="text-xs text-muted-foreground">{order.receiverPhone}</p>
        </div>
      ),
    },
    {
      key: "items",
      header: "Sản phẩm",
      cell: (order) => (
        <span className="line-clamp-2 min-w-48 text-muted-foreground">
          {order.orderItems.map((item) => `${item.productName} × ${item.quantity}`).join(", ")}
        </span>
      ),
    },
    { key: "total", header: "Tổng", align: "right", cell: (order) => formatMoney(order.totalAmount, order.currency) },
    {
      key: "status",
      header: "Trạng thái",
      cell: (order) => (
        <div className="flex flex-col items-start gap-1">
          <StatusBadge value={order.orderFulfillmentStatus} map={ORDER_STATUS} />
          <StatusBadge value={order.paymentState} map={PAYMENT_STATUS} />
        </div>
      ),
    },
    {
      key: "actions",
      header: <span className="sr-only">Thao tác</span>,
      align: "right",
      cell: (order) =>
        order.orderFulfillmentStatus === OrderStatus.PendingConfirmation ? (
          <Button
            size="sm"
            loading={confirm.isPending && confirm.variables === order.orderID}
            onClick={() => confirm.mutate(order.orderID)}
          >
            Xác nhận
          </Button>
        ) : null,
    },
  ];

  return (
    <div className="space-y-4">
      <div className="flex flex-wrap items-end gap-3">
        <form
          role="search"
          className="flex min-w-64 flex-1 gap-2"
          onSubmit={(event) => {
            event.preventDefault();
            go({ search: search.trim() || undefined });
          }}
        >
          <Input
            aria-label="Tìm đơn"
            placeholder="Mã đơn, tên hoặc SĐT người nhận"
            value={search}
            onChange={(event) => setSearch(event.target.value)}
          />
          <Button type="submit" variant="outline" size="icon" aria-label="Tìm">
            <Search />
          </Button>
        </form>
        <Select
          aria-label="Trạng thái đơn"
          className="w-48"
          value={query.status ?? ""}
          onChange={(event) =>
            go({ status: event.target.value === "" ? undefined : (Number(event.target.value) as OrderStatusValue) })
          }
        >
          <option value="">Mọi trạng thái</option>
          {Object.entries(ORDER_STATUS).map(([value, { label }]) => (
            <option key={value} value={value}>
              {label}
            </option>
          ))}
        </Select>
        <Select
          aria-label="Thanh toán"
          className="w-44"
          value={query.paymentStatus ?? ""}
          onChange={(event) =>
            go({
              paymentStatus: event.target.value === "" ? undefined : (Number(event.target.value) as PaymentStatusValue),
            })
          }
        >
          <option value="">Mọi thanh toán</option>
          {Object.entries(PAYMENT_STATUS).map(([value, { label }]) => (
            <option key={value} value={value}>
              {label}
            </option>
          ))}
        </Select>
        <Input
          aria-label="Từ ngày"
          type="date"
          className="w-40"
          value={query.from ?? ""}
          onChange={(event) => go({ from: event.target.value || undefined })}
        />
        <Input
          aria-label="Đến ngày"
          type="date"
          className="w-40"
          value={query.to ?? ""}
          onChange={(event) => go({ to: event.target.value || undefined })}
        />
      </div>

      {orders.isError ? <Alert tone="danger" title={errorMessage(orders.error)} /> : null}
      {confirm.isError ? <Alert tone="danger" title={errorMessage(confirm.error)} /> : null}

      <DataTable
        columns={columns}
        rows={orders.data?.items}
        rowKey={(order) => order.orderID}
        isLoading={orders.isPending}
        emptyTitle="Không có đơn phù hợp"
      />

      {orders.data ? (
        <div className="flex items-center justify-between gap-4">
          <p className="text-sm text-muted-foreground">{orders.data.totalItems} đơn</p>
          <Pagination
            currentPage={orders.data.currentPage}
            totalPages={orders.data.totalPages}
            onPageChange={(page) => go({ page })}
          />
        </div>
      ) : null}
    </div>
  );
}
