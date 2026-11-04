"use client";

import { Search } from "lucide-react";
import Link from "next/link";
import { useRouter, useSearchParams } from "next/navigation";
import { useState } from "react";
import { StatusBadge } from "@/components/common/data-display";
import { DataTable, type Column } from "@/components/common/data-table";
import { Pagination } from "@/components/common/pagination";
import { Button } from "@/components/ui/button";
import { Alert } from "@/components/ui/feedback";
import { Input, Select } from "@/components/ui/input";
import type { AfterSaleSummary } from "@/features/after-sales/after-sales-api";
import {
  AFTER_SALE_TYPE,
  reasonLabel,
  REQUEST_STATUS,
  RETURN_METHOD_LABEL,
} from "@/features/after-sales/after-sale-rules";
import { errorMessage } from "@/lib/api/errors";
import { cn } from "@/lib/cn";
import { formatDateTime } from "@/lib/format";
import { adminAfterSalesHref, parseAdminAfterSaleFilters, type AdminAfterSaleFilters } from "./after-sale-admin-filters";
import { ADMIN_AFTER_SALE_TABS, tabStatuses } from "./after-sale-admin-rules";
import { useAdminAfterSales } from "./after-sales-admin-api";

// Danh sách yêu cầu đổi / trả (Admin, kho): tab theo trạng thái, lọc loại, tìm theo mã yêu cầu / mã đơn / ghi chú
export function AdminAfterSaleList() {
  const router = useRouter();
  const filters = parseAdminAfterSaleFilters(useSearchParams());
  const list = useAdminAfterSales({
    statuses: tabStatuses(filters.tab).statuses,
    type: filters.type,
    search: filters.search,
    page: filters.page,
  });
  const [search, setSearch] = useState(filters.search ?? "");
  const go = (patch: Partial<AdminAfterSaleFilters>) =>
    router.replace(adminAfterSalesHref(filters, patch), { scroll: false });

  const columns: Column<AfterSaleSummary>[] = [
    {
      key: "request",
      header: "Yêu cầu",
      cell: (row) => (
        <div className="min-w-32">
          <Link href={`/admin/after-sales/${row.afterSaleId}`} className="font-medium hover:underline">
            #{row.afterSaleId}
          </Link>
          <p className="text-xs text-muted-foreground">{formatDateTime(row.requestedAt)}</p>
        </div>
      ),
    },
    {
      key: "order",
      header: "Đơn",
      cell: (row) => (
        <Link href={`/admin/orders/${row.orderId}`} className="hover:underline">
          #{row.orderId}
        </Link>
      ),
    },
    {
      key: "type",
      header: "Loại / lý do",
      cell: (row) => (
        <div className="min-w-44">
          <p className="font-medium">{AFTER_SALE_TYPE[row.afterSaleType]}</p>
          <p className="text-xs text-muted-foreground">
            {reasonLabel(row.afterSaleType, row.afterSaleType === 0 ? row.returnReason : row.exchangeReason)}
          </p>
        </div>
      ),
    },
    { key: "method", header: "Cách gửi trả", cell: (row) => RETURN_METHOD_LABEL[row.returnMethod] ?? "—" },
    {
      key: "status",
      header: "Trạng thái",
      cell: (row) => <StatusBadge value={row.afterSaleRequestStatus} map={REQUEST_STATUS} />,
    },
  ];

  return (
    <div className="space-y-4">
      <div className="flex flex-wrap gap-2" role="tablist" aria-label="Lọc theo trạng thái">
        {ADMIN_AFTER_SALE_TABS.map((tab) => (
          <button
            key={tab.key}
            type="button"
            role="tab"
            aria-selected={filters.tab === tab.key}
            onClick={() => go({ tab: tab.key })}
            className={cn(
              "rounded-full px-4 py-2 text-sm font-medium",
              filters.tab === tab.key ? "bg-ink text-ink-foreground" : "bg-muted hover:bg-secondary",
            )}
          >
            {tab.label}
          </button>
        ))}
      </div>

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
            aria-label="Tìm yêu cầu"
            placeholder="Mã yêu cầu, mã đơn hoặc ghi chú"
            value={search}
            onChange={(event) => setSearch(event.target.value)}
          />
          <Button type="submit" variant="outline" size="icon" aria-label="Tìm">
            <Search />
          </Button>
        </form>
        <Select
          aria-label="Loại yêu cầu"
          className="w-40"
          value={filters.type ?? ""}
          onChange={(event) =>
            go({ type: event.target.value === "" ? undefined : (Number(event.target.value) as 0 | 1) })
          }
        >
          <option value="">Trả và đổi</option>
          <option value="0">{AFTER_SALE_TYPE[0]}</option>
          <option value="1">{AFTER_SALE_TYPE[1]}</option>
        </Select>
      </div>

      {list.isError ? <Alert tone="danger" title={errorMessage(list.error)} /> : null}

      <DataTable
        columns={columns}
        rows={list.data?.items}
        rowKey={(row) => row.afterSaleId}
        isLoading={list.isPending}
        emptyTitle="Không có yêu cầu phù hợp"
      />

      {list.data ? (
        <div className="flex items-center justify-between gap-4">
          <p className="text-sm text-muted-foreground">{list.data.totalItems} yêu cầu</p>
          <Pagination
            currentPage={list.data.currentPage}
            totalPages={list.data.totalPages}
            onPageChange={(page) => go({ page })}
          />
        </div>
      ) : null}
    </div>
  );
}
