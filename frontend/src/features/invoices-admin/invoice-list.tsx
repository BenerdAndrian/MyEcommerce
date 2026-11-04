"use client";

import { Play } from "lucide-react";
import Link from "next/link";
import { useRouter, useSearchParams } from "next/navigation";
import { useState } from "react";
import { StatusBadge } from "@/components/common/data-display";
import { DataTable, type Column } from "@/components/common/data-table";
import { Pagination } from "@/components/common/pagination";
import { Button } from "@/components/ui/button";
import { Alert, Badge } from "@/components/ui/feedback";
import { Input, Select } from "@/components/ui/input";
import { errorMessage } from "@/lib/api/errors";
import { cn } from "@/lib/cn";
import { formatDateTime, formatMoney } from "@/lib/format";
import {
  ADJUSTMENT_KIND,
  INVOICE_STATUS,
  attentionReasons,
  invoicesHref,
  parseInvoiceQuery,
  type SalesInvoice,
} from "./invoice-admin-rules";
import { useAdminInvoices, useInvoiceAction, useInvoiceAdjustments } from "./invoices-admin-api";

// Danh sách hóa đơn điện tử: tab "Cần xử lý" (lỗi / cần kiểm tra / cần điều chỉnh) hoặc tất cả, lọc trạng thái + mã đơn
// trên URL; việc điều chỉnh / thay thế cần làm tay; lập tay cho đơn đã giao; chạy phát hành ngay (khi worker nền tắt).
export function InvoiceList() {
  const params = useSearchParams();
  const router = useRouter();
  const query = parseInvoiceQuery(params);
  const invoices = useAdminInvoices(query);
  const manual = useInvoiceAdjustments(undefined, true);
  const action = useInvoiceAction();
  const [orderSearch, setOrderSearch] = useState(query.orderId ? String(query.orderId) : "");
  const [createOrder, setCreateOrder] = useState("");
  const go = (patch: Parameters<typeof invoicesHref>[1]) =>
    router.replace(invoicesHref(query, patch), { scroll: false });

  const columns: Column<SalesInvoice>[] = [
    {
      key: "invoice",
      header: "Hóa đơn",
      cell: (row) => (
        <div className="min-w-40">
          <p className="font-medium">{row.invoiceNo ? `${row.series ?? ""} · số ${row.invoiceNo}` : row.reference}</p>
          <p className="text-xs text-muted-foreground">Đơn #{row.orderId}</p>
        </div>
      ),
    },
    {
      key: "buyer",
      header: "Người mua",
      cell: (row) => (
        <div className="min-w-40">
          <p className="line-clamp-1">{row.buyerName}</p>
          {row.buyerTaxCode ? <p className="text-xs text-muted-foreground">MST {row.buyerTaxCode}</p> : null}
        </div>
      ),
    },
    {
      key: "total",
      header: "Tổng tiền",
      align: "right",
      cell: (row) => <span className="tabular-nums">{formatMoney(row.totalAmount, row.currency)}</span>,
    },
    {
      key: "status",
      header: "Trạng thái",
      cell: (row) => (
        <div className="space-y-1">
          <StatusBadge value={row.status} map={INVOICE_STATUS} />
          {attentionReasons(row).length > 0 ? <Badge tone="danger">Cần xử lý</Badge> : null}
        </div>
      ),
    },
    {
      key: "date",
      header: "Ngày",
      cell: (row) => <span className="text-xs">{formatDateTime(row.issuedAt ?? row.createdAt)}</span>,
    },
  ];

  return (
    <div className="space-y-6">
      {manual.data && manual.data.length > 0 ? (
        <Alert
          tone="warning"
          title={`${manual.data.length} hóa đơn điều chỉnh / thay thế cần làm tay trên cổng nhà cung cấp`}
        >
          <ul className="mt-1 space-y-0.5">
            {manual.data.slice(0, 5).map((adj) => (
              <li key={adj.adjustmentId}>
                <Link
                  href={`/admin/invoices/${adj.salesInvoiceId}`}
                  className="font-medium underline-offset-4 hover:underline"
                >
                  {ADJUSTMENT_KIND[adj.kind]} {adj.reference}
                </Link>{" "}
                · {formatMoney(adj.totalAmount)}
              </li>
            ))}
          </ul>
        </Alert>
      ) : null}

      <div className="flex flex-wrap items-end gap-3">
        <div className="flex gap-1 rounded-full bg-muted p-1" role="tablist">
          {[
            { label: "Cần xử lý", attention: true },
            { label: "Tất cả", attention: false },
          ].map((tab) => (
            <button
              key={tab.label}
              type="button"
              role="tab"
              aria-selected={query.attention === tab.attention}
              onClick={() => go({ attention: tab.attention })}
              className={cn(
                "rounded-full px-4 py-1.5 text-sm font-medium",
                query.attention === tab.attention ? "bg-ink text-ink-foreground" : "hover:bg-card",
              )}
            >
              {tab.label}
            </button>
          ))}
        </div>
        <Select
          aria-label="Trạng thái hóa đơn"
          className="w-auto"
          value={query.status ?? ""}
          onChange={(e) => go({ status: e.target.value === "" ? undefined : Number(e.target.value) })}
        >
          <option value="">Mọi trạng thái</option>
          {Object.entries(INVOICE_STATUS).map(([value, status]) => (
            <option key={value} value={value}>
              {status.label}
            </option>
          ))}
        </Select>
        <form
          className="flex gap-2"
          onSubmit={(e) => {
            e.preventDefault();
            go({ orderId: Number(orderSearch) || undefined });
          }}
        >
          <Input
            aria-label="Tìm theo mã đơn"
            placeholder="Mã đơn"
            inputMode="numeric"
            className="w-32"
            value={orderSearch}
            onChange={(e) => setOrderSearch(e.target.value.replace(/\D/g, ""))}
          />
          <Button type="submit" variant="outline">
            Tìm
          </Button>
        </form>
        <Button
          variant="outline"
          className="ml-auto"
          loading={action.isPending && action.variables?.kind === "process"}
          onClick={() => action.mutate({ kind: "process" })}
        >
          <Play /> Phát hành hóa đơn đến hạn
        </Button>
      </div>

      {action.isSuccess && action.variables?.kind === "process" ? (
        <Alert
          tone="success"
          title={`Đã chạy: ${(action.data as { issued: number }).issued} hóa đơn, ${(action.data as { adjusted: number }).adjusted} điều chỉnh.`}
        />
      ) : null}
      {action.isError ? <Alert tone="danger" title={errorMessage(action.error)} /> : null}
      {invoices.isError ? <Alert tone="danger" title={errorMessage(invoices.error)} /> : null}

      <DataTable
        columns={columns}
        rows={invoices.data?.items}
        rowKey={(row) => row.invoiceId}
        isLoading={invoices.isPending}
        emptyTitle={query.attention ? "Không có hóa đơn cần xử lý" : "Chưa có hóa đơn"}
        onRowClick={(row) => router.push(`/admin/invoices/${row.invoiceId}`)}
      />
      {invoices.data ? (
        <Pagination
          currentPage={invoices.data.currentPage}
          totalPages={invoices.data.totalPages}
          onPageChange={(page) => go({ page })}
        />
      ) : null}

      <form
        className="flex flex-wrap items-end gap-2 rounded-2xl border border-border bg-card p-4 text-sm"
        onSubmit={async (e) => {
          e.preventDefault();
          const orderId = Number(createOrder);
          if (!orderId) return;
          try {
            const created = (await action.mutateAsync({ kind: "createForOrder", orderId })) as SalesInvoice;
            router.push(`/admin/invoices/${created.invoiceId}`);
          } catch {
            // lỗi hiện ở đầu danh sách
          }
        }}
      >
        <label className="space-y-1">
          <span className="block font-medium">Lập hóa đơn cho đơn đã giao (sự kiện bị sót)</span>
          <Input
            placeholder="Mã đơn"
            inputMode="numeric"
            className="w-40"
            value={createOrder}
            onChange={(e) => setCreateOrder(e.target.value.replace(/\D/g, ""))}
          />
        </label>
        <Button
          type="submit"
          variant="outline"
          disabled={!createOrder}
          loading={action.isPending && action.variables?.kind === "createForOrder"}
        >
          Lập hóa đơn
        </Button>
      </form>
    </div>
  );
}
