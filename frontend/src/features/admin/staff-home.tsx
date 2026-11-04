"use client";

import { Boxes, MessagesSquare, PackageCheck, RotateCcw, type LucideIcon } from "lucide-react";
import Link from "next/link";
import { useAdminAfterSales } from "@/features/after-sales-admin/after-sales-admin-api";
import { RequestStatus } from "@/features/after-sales/after-sale-rules";
import { useWarehouseQueue } from "@/features/fulfillment/packing-api";
import { hasRole } from "@/lib/auth/roles";
import { formatNumber } from "@/lib/format";

// Trang Tổng quan của nhân viên (không phải Admin): việc cần làm hôm nay + lối tắt tới đúng màn của vai trò.
// Nhân viên kho: số đơn đang chờ đóng gói ở kho mình (backend tự lọc theo kho được phân công), yêu cầu đổi / trả
// đang xử lý (chờ nhận hàng trả), tồn kho, chat (nếu được cấp quyền).
export function StaffHome({ roles }: { roles: string[] }) {
  const warehouse = hasRole(roles, "Warehouse");
  return (
    <div className="space-y-6">
      {warehouse ? <WarehouseTasks /> : null}
      <p className="text-sm text-muted-foreground">Các màn khác của vai trò bạn nằm ở menu bên trái.</p>
    </div>
  );
}

function WarehouseTasks() {
  const queue = useWarehouseQueue({ statuses: [], page: 1 });
  const afterSales = useAdminAfterSales({ statuses: [RequestStatus.Approved], page: 1 });
  return (
    <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-4">
      <TaskCard
        href="/admin/fulfillment"
        icon={PackageCheck}
        label="Đơn chờ đóng gói"
        value={queue.data ? formatNumber(queue.data.totalItems) : queue.isError ? "—" : "…"}
        hint="Quét hàng, cân đo, mua nhãn, in nhãn"
        emphasis
      />
      <TaskCard
        href="/admin/after-sales?tab=open"
        icon={RotateCcw}
        label="Đổi / trả đang xử lý"
        value={afterSales.data ? formatNumber(afterSales.data.totalItems) : afterSales.isError ? "—" : "…"}
        hint="Nhận hàng trả, kiểm hàng, gửi hàng đổi"
      />
      <TaskCard href="/admin/inventory" icon={Boxes} label="Tồn kho" hint="Xem tồn của kho bạn phụ trách" />
      <TaskCard href="/admin/chat" icon={MessagesSquare} label="Chat với khách" hint="Khi được cấp quyền chat" />
    </div>
  );
}

function TaskCard({
  href,
  icon: Icon,
  label,
  value,
  hint,
  emphasis,
}: {
  href: string;
  icon: LucideIcon;
  label: string;
  value?: string;
  hint: string;
  emphasis?: boolean;
}) {
  return (
    <Link
      href={href}
      className={
        emphasis
          ? "space-y-2 rounded-2xl bg-ink p-5 text-ink-foreground hover:opacity-95"
          : "space-y-2 rounded-2xl border border-border bg-card p-5 hover:border-ink"
      }
    >
      <Icon className="size-5" />
      <p className="text-xs font-semibold uppercase tracking-[0.14em] opacity-70">{label}</p>
      {value !== undefined ? <p className="display text-3xl tabular-nums">{value}</p> : null}
      <p className="text-xs opacity-70">{hint}</p>
    </Link>
  );
}
