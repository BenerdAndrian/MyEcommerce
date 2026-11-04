"use client";

import Link from "next/link";
import { useState } from "react";
import { Alert, Skeleton } from "@/components/ui/feedback";
import { StaffHome } from "@/features/admin/staff-home";
import { useSession } from "@/features/auth/session-context";
import { errorMessage } from "@/lib/api/errors";
import { hasRole } from "@/lib/auth/roles";
import { cn } from "@/lib/cn";
import { formatMoney, formatNumber } from "@/lib/format";
import { SalesChart } from "./sales-chart";
import {
  useLowStock,
  useOverview,
  useProfit,
  useSales,
  useTopProducts,
  type StatisticsOverview,
} from "./statistics-api";
import { RANGE_PRESETS, groupByFor, rangeFor, statusBreakdown, type RangeKey } from "./statistics-rules";

// Trang Tổng quan quản trị: số liệu bán hàng của Admin theo khoảng ngày (7 / 30 / 90 ngày, tháng, năm).
// Nhân viên kho / kế toán không xem được thống kê (API chỉ Admin) → trang việc cần làm theo vai trò (StaffHome).
export function AdminDashboard() {
  const { user, isLoading } = useSession();
  if (isLoading) return <Skeleton className="h-64" />;
  if (!user || !hasRole(user.roles, "Admin")) {
    return user ? <StaffHome roles={user.roles} /> : null;
  }
  return <Dashboard />;
}

function Dashboard() {
  const [rangeKey, setRangeKey] = useState<RangeKey>("30d");
  const range = rangeFor(rangeKey, new Date());
  const overview = useOverview(range);
  const sales = useSales(range, groupByFor(range));
  const profit = useProfit(range);
  const top = useTopProducts(range);
  const lowStock = useLowStock();

  return (
    <div className="space-y-6">
      <div className="flex flex-wrap gap-2" role="radiogroup" aria-label="Khoảng thời gian">
        {RANGE_PRESETS.map((preset) => (
          <button
            key={preset.key}
            type="button"
            role="radio"
            aria-checked={preset.key === rangeKey}
            onClick={() => setRangeKey(preset.key)}
            className={cn(
              "rounded-full border px-4 py-1.5 text-sm font-medium",
              preset.key === rangeKey
                ? "border-ink bg-ink text-ink-foreground"
                : "border-border bg-card hover:border-ink",
            )}
          >
            {preset.label}
          </button>
        ))}
      </div>

      {overview.isError ? <Alert tone="danger" title={errorMessage(overview.error)} /> : null}
      {overview.isPending ? (
        <Skeleton className="h-32" />
      ) : overview.data ? (
        <KpiGrid data={overview.data} profit={profit.data} />
      ) : null}

      <section className="rounded-2xl border border-border bg-card p-5">
        {sales.isPending ? (
          <Skeleton className="h-64" />
        ) : sales.isError ? (
          <Alert tone="danger" title={errorMessage(sales.error)} />
        ) : (
          <SalesChart series={sales.data} />
        )}
      </section>

      <div className="grid gap-6 lg:grid-cols-2">
        <section className="space-y-3 rounded-2xl border border-border bg-card p-5">
          <h2 className="text-lg font-semibold">Bán chạy theo doanh thu</h2>
          {top.isPending ? <Skeleton className="h-40" /> : null}
          {top.isError ? <Alert tone="danger" title={errorMessage(top.error)} /> : null}
          {top.data?.length === 0 ? (
            <p className="text-sm text-muted-foreground">Chưa có đơn đã thanh toán trong khoảng này.</p>
          ) : null}
          <ol className="divide-y divide-border text-sm">
            {top.data?.map((row, index) => (
              <li key={row.productVariantId} className="flex items-center gap-3 py-2">
                <span className="w-5 text-xs text-muted-foreground tabular-nums">{index + 1}</span>
                <span className="min-w-0 flex-1">
                  <Link href={`/admin/products/${row.productId}`} className="line-clamp-1 font-medium hover:underline">
                    {row.productName}
                  </Link>
                  <span className="text-xs text-muted-foreground">
                    {row.sku} · bán {formatNumber(row.quantitySold)}
                    {row.quantityReturned > 0 ? ` · trả ${formatNumber(row.quantityReturned)}` : ""}
                  </span>
                </span>
                <span className="font-semibold tabular-nums">{formatMoney(row.revenue)}</span>
              </li>
            ))}
          </ol>
        </section>

        <section className="space-y-3 rounded-2xl border border-border bg-card p-5">
          <div className="flex items-center justify-between">
            <h2 className="text-lg font-semibold">Sắp hết hàng</h2>
            <Link href="/admin/inventory" className="text-xs font-semibold underline-offset-4 hover:underline">
              Tồn kho
            </Link>
          </div>
          {lowStock.isPending ? <Skeleton className="h-40" /> : null}
          {lowStock.isError ? <Alert tone="danger" title={errorMessage(lowStock.error)} /> : null}
          {lowStock.data?.length === 0 ? (
            <p className="text-sm text-muted-foreground">Không có hàng dưới mức tồn tối thiểu.</p>
          ) : null}
          <ul className="divide-y divide-border text-sm">
            {lowStock.data?.map((row) => (
              <li key={`${row.warehouseId}-${row.productVariantId}`} className="flex items-center gap-3 py-2">
                <span className="min-w-0 flex-1">
                  <span className="line-clamp-1 font-medium">{row.productName}</span>
                  <span className="text-xs text-muted-foreground">
                    {row.sku} · {row.warehouseName}
                    {row.incomingQuantity > 0 ? ` · đang về ${row.incomingQuantity}` : ""}
                  </span>
                </span>
                <span className="text-right tabular-nums">
                  <span className={cn("font-semibold", row.available <= 0 && "text-danger")}>{row.available}</span>
                  <span className="block text-xs text-muted-foreground">tối thiểu {row.minQuantity}</span>
                </span>
              </li>
            ))}
          </ul>
        </section>
      </div>
    </div>
  );
}

function KpiGrid({ data, profit }: { data: StatisticsOverview; profit: ReturnType<typeof useProfit>["data"] }) {
  const statuses = statusBreakdown(data.ordersByStatus).slice(0, 4);
  return (
    <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-4">
      <Kpi
        label="Doanh thu thuần"
        value={formatMoney(data.netRevenue, data.currency)}
        hint={`Gộp ${formatMoney(data.grossRevenue, data.currency)} · hoàn ${formatMoney(data.refunds, data.currency)}`}
        emphasis
      />
      <Kpi
        label="Lợi nhuận gộp"
        value={profit ? formatMoney(profit.grossProfit, data.currency) : "…"}
        hint={
          profit
            ? `${profit.grossMarginPercent === null ? "—" : `${profit.grossMarginPercent.toLocaleString("vi-VN")}%`} biên · giá vốn ${formatMoney(profit.costOfGoodsSold, data.currency)}${profit.unitsSoldWithoutCost > 0 ? ` · ${profit.unitsSoldWithoutCost} sp chưa có giá vốn` : ""}`
            : undefined
        }
      />
      <Kpi
        label="Đơn hàng"
        value={`${formatNumber(data.paidOrders)} đã trả`}
        hint={`${formatNumber(data.orders)} đơn tạo · ${formatNumber(data.cancelledOrders)} hủy · TB ${formatMoney(data.averageOrderValue, data.currency)}/đơn`}
      />
      <Kpi
        label="Khách hàng"
        value={`${formatNumber(data.buyingCustomers)} khách mua`}
        hint={`${formatNumber(data.newCustomers)} khách mới · giảm giá ${formatMoney(data.discountsGiven, data.currency)} · phí ship ${formatMoney(data.shippingFeesCollected, data.currency)}`}
      />
      {statuses.length > 0 ? (
        <div className="rounded-2xl border border-border bg-card p-4 text-sm sm:col-span-2 xl:col-span-4">
          <p className="mb-2 text-xs font-semibold uppercase tracking-[0.14em] text-muted-foreground">
            Đơn theo trạng thái
          </p>
          <ul className="flex flex-wrap gap-x-6 gap-y-1">
            {statuses.map((status) => (
              <li key={status.label}>
                {status.label}: <span className="font-semibold tabular-nums">{formatNumber(status.count)}</span>
              </li>
            ))}
          </ul>
        </div>
      ) : null}
    </div>
  );
}

function Kpi({ label, value, hint, emphasis }: { label: string; value: string; hint?: string; emphasis?: boolean }) {
  return (
    <div
      className={cn(
        "space-y-1 rounded-2xl p-5",
        emphasis ? "bg-ink text-ink-foreground" : "border border-border bg-card",
      )}
    >
      <p
        className={cn(
          "text-xs font-semibold uppercase tracking-[0.14em]",
          emphasis ? "text-ink-foreground/60" : "text-muted-foreground",
        )}
      >
        {label}
      </p>
      <p className="display text-2xl tabular-nums">{value}</p>
      {hint ? (
        <p className={cn("text-xs", emphasis ? "text-ink-foreground/70" : "text-muted-foreground")}>{hint}</p>
      ) : null}
    </div>
  );
}
