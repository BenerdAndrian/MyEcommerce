"use client";

import { RotateCcw } from "lucide-react";
import Link from "next/link";
import { useState } from "react";
import { EmptyState, StatusBadge } from "@/components/common/data-display";
import { Pagination } from "@/components/common/pagination";
import { Button } from "@/components/ui/button";
import { Alert, Skeleton } from "@/components/ui/feedback";
import { errorMessage } from "@/lib/api/errors";
import { formatDateTime } from "@/lib/format";
import { AFTER_SALE_TYPE, reasonLabel, REQUEST_STATUS } from "./after-sale-rules";
import { useMyAfterSales } from "./after-sales-api";

// Danh sách yêu cầu đổi / trả của khách (mới nhất trước, phân trang ở backend)
export function AfterSaleList() {
  const [page, setPage] = useState(1);
  const list = useMyAfterSales(page);

  return (
    <div className="space-y-6">
      <header className="space-y-2">
        <p className="eyebrow">Tài khoản</p>
        <h1 className="display text-4xl">Đổi / trả</h1>
        <p className="text-sm text-muted-foreground">Gửi yêu cầu từ trang chi tiết đơn hàng đã giao.</p>
      </header>

      {list.isPending ? (
        <Skeleton className="h-48" />
      ) : list.isError ? (
        <Alert tone="danger" title={errorMessage(list.error)} />
      ) : list.data.items.length === 0 ? (
        <EmptyState
          icon={RotateCcw}
          title="Chưa có yêu cầu đổi / trả"
          description="Mở một đơn đã giao và chọn “Đổi / trả” ở sản phẩm cần xử lý."
          action={
            <Button asChild>
              <Link href="/account/orders">Xem đơn hàng</Link>
            </Button>
          }
        />
      ) : (
        <>
          <ul className="space-y-3">
            {list.data.items.map((item) => (
              <li key={item.afterSaleId}>
                <Link
                  href={`/account/returns/${item.afterSaleId}`}
                  className="flex flex-wrap items-center justify-between gap-3 rounded-2xl border border-border bg-card p-4 hover:border-ink"
                >
                  <span className="space-y-1">
                    <span className="block font-semibold">
                      {AFTER_SALE_TYPE[item.afterSaleType]} #{item.afterSaleId} · Đơn #{item.orderId}
                    </span>
                    <span className="block text-sm text-muted-foreground">
                      {reasonLabel(item.afterSaleType, item.afterSaleType === 0 ? item.returnReason : item.exchangeReason)} ·{" "}
                      {formatDateTime(item.requestedAt)}
                    </span>
                  </span>
                  <StatusBadge value={item.afterSaleRequestStatus} map={REQUEST_STATUS} />
                </Link>
              </li>
            ))}
          </ul>
          <Pagination currentPage={list.data.currentPage} totalPages={list.data.totalPages} onPageChange={setPage} />
        </>
      )}
    </div>
  );
}
