"use client";

import { Search } from "lucide-react";
import Link from "next/link";
import { useState } from "react";
import { StatusBadge } from "@/components/common/data-display";
import { DataTable, type Column } from "@/components/common/data-table";
import { Pagination } from "@/components/common/pagination";
import { Button } from "@/components/ui/button";
import { Alert, Badge } from "@/components/ui/feedback";
import { Input, Select } from "@/components/ui/input";
import { useMyWarehouses } from "@/features/warehouses/warehouse-api";
import { errorMessage } from "@/lib/api/errors";
import { cn } from "@/lib/cn";
import { formatDateTime, formatNumber } from "@/lib/format";
import { useWarehouseQueue, type QueueItem } from "./packing-api";
import { QUEUE_TABS, WAREHOUSE_ORDER_STATUS, queueQuery, type QueueTabKey } from "./packing-status";

const COLUMNS: Column<QueueItem>[] = [
  {
    key: "order",
    header: "Đơn",
    cell: (row) => (
      <div>
        <Link href={`/admin/fulfillment/${row.orderId}/${row.warehouseId}`} className="font-medium hover:underline">
          #{row.orderId}
        </Link>
        <p className="text-xs text-muted-foreground">{formatDateTime(row.orderCreatedAt)}</p>
      </div>
    ),
  },
  { key: "warehouse", header: "Kho", cell: (row) => row.warehouseName },
  {
    key: "receiver",
    header: "Giao tới",
    cell: (row) => (
      <div>
        <p>{row.receiverName}</p>
        <p className="text-xs text-muted-foreground">{row.shippingProvinceName ?? "—"}</p>
      </div>
    ),
  },
  { key: "qty", header: "Số lượng", align: "right", cell: (row) => formatNumber(row.totalQuantity) },
  {
    key: "status",
    header: "Trạng thái",
    cell: (row) => (
      <div className="flex flex-col items-start gap-1">
        <StatusBadge value={row.status} map={WAREHOUSE_ORDER_STATUS} />
        {row.shipmentsWithoutLabel > 0 ? (
          <span className="text-xs text-muted-foreground">
            {row.shipmentsWithoutLabel}/{row.shipmentCount} kiện chưa có nhãn
          </span>
        ) : null}
        {row.shipmentsNeedingReplacement > 0 ? <Badge tone="warning">Cần nhãn mới</Badge> : null}
      </div>
    ),
  },
];

// Hàng đợi của kho (Admin thấy mọi kho, nhân viên chỉ kho được phân công — danh sách kho lấy từ my-warehouses):
// lọc theo bước đóng gói, tab lịch sử (đang giao, đã giao / đóng), tìm mã đơn ở mọi trạng thái
export function WarehouseQueue() {
  const warehouses = useMyWarehouses();
  const [warehouseId, setWarehouseId] = useState<number | undefined>();
  const [tab, setTab] = useState<QueueTabKey>("todo");
  const [search, setSearch] = useState("");
  const [applied, setApplied] = useState<string | undefined>();
  const [page, setPage] = useState(1);
  const { statuses, newestFirst } = queueQuery(tab, applied);
  const queue = useWarehouseQueue({ warehouseId, statuses, search: applied, page, newestFirst });
  // Một kho: không cần bộ lọc
  const showWarehouseFilter = (warehouses.data?.length ?? 0) > 1;

  return (
    <div className="space-y-4">
      {warehouses.data?.length === 0 ? (
        <Alert tone="warning" title="Bạn chưa được phân công kho nào">
          Nhờ quản trị viên phân công kho ở màn Kho để thấy đơn cần đóng gói.
        </Alert>
      ) : null}
      <div className="flex flex-wrap items-end gap-3">
        {showWarehouseFilter ? (
        <Select
          aria-label="Kho"
          className="w-56"
          value={warehouseId ?? ""}
          onChange={(event) => {
            setWarehouseId(Number(event.target.value) || undefined);
            setPage(1);
          }}
        >
          <option value="">Mọi kho</option>
          {(warehouses.data ?? []).map((warehouse) => (
            <option key={warehouse.warehouseId} value={warehouse.warehouseId}>
              {warehouse.warehouseName}
              {warehouse.isActive ? "" : " (ngừng hoạt động)"}
            </option>
          ))}
        </Select>
        ) : null}
        <form
          role="search"
          className="flex gap-2"
          onSubmit={(event) => {
            event.preventDefault();
            setApplied(search.trim() || undefined);
            setPage(1);
          }}
        >
          <Input
            aria-label="Mã đơn"
            placeholder="Mã đơn (mọi trạng thái)"
            inputMode="numeric"
            value={search}
            onChange={(e) => setSearch(e.target.value)}
          />
          <Button type="submit" variant="outline" size="icon" aria-label="Tìm">
            <Search />
          </Button>
        </form>
      </div>
      <div className="flex gap-2 overflow-x-auto [scrollbar-width:none]" role="tablist" aria-label="Bước đóng gói">
        {QUEUE_TABS.map((item) => (
          <button
            key={item.key}
            type="button"
            role="tab"
            aria-selected={!applied && tab === item.key}
            onClick={() => {
              setTab(item.key);
              setPage(1);
              // Chọn tab = bỏ tìm theo mã đơn
              setSearch("");
              setApplied(undefined);
            }}
            className={cn(
              "shrink-0 rounded-full px-4 py-2 text-sm font-medium",
              !applied && tab === item.key ? "bg-ink text-ink-foreground" : "bg-muted hover:bg-secondary",
            )}
          >
            {item.label}
          </button>
        ))}
      </div>
      {queue.isError ? <Alert tone="danger" title={errorMessage(queue.error)} /> : null}
      <DataTable
        columns={COLUMNS}
        rows={queue.data?.items}
        rowKey={(row) => row.orderWarehouseId}
        isLoading={queue.isPending}
        emptyTitle={applied ? `Không có đơn #${applied} ở kho của bạn` : "Không có đơn ở bước này"}
      />
      {queue.data ? (
        <div className="flex items-center justify-between gap-4">
          <p className="text-sm text-muted-foreground">{queue.data.totalItems} đơn</p>
          <Pagination currentPage={queue.data.currentPage} totalPages={queue.data.totalPages} onPageChange={setPage} />
        </div>
      ) : null}
    </div>
  );
}
