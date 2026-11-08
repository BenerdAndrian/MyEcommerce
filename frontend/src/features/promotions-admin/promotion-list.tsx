"use client";

import { Plus, Search } from "lucide-react";
import Link from "next/link";
import { useState } from "react";
import { StatusBadge } from "@/components/common/data-display";
import { DataTable, type Column } from "@/components/common/data-table";
import { Pagination } from "@/components/common/pagination";
import { Button } from "@/components/ui/button";
import { Alert, Badge } from "@/components/ui/feedback";
import { Input, Select } from "@/components/ui/input";
import { errorMessage } from "@/lib/api/errors";
import { formatDateTime } from "@/lib/format";
import { channelLabel, PROMOTION_STATE, promotionState } from "./promotion-rules";
import { useAdminPromotions, usePromotionMutations, type PromotionSummary } from "./promotions-api";

// Danh sách khuyến mãi (Admin): trạng thái theo thời gian, loại (tự áp / cần mã), kênh, lượt dùng; bật / tắt nhanh
export function PromotionList() {
  const [search, setSearch] = useState("");
  const [query, setQuery] = useState<{ search?: string; active?: boolean; userApplied?: boolean; page: number }>({
    page: 1,
  });
  const list = useAdminPromotions(query);
  const { toggle } = usePromotionMutations();

  const columns: Column<PromotionSummary>[] = [
    {
      key: "name",
      header: "Khuyến mãi",
      cell: (p) => (
        <div className="min-w-48">
          <Link href={`/admin/promotions/${p.promotionId}`} className="font-medium hover:underline">
            {p.promotionName}
          </Link>
          <p className="font-mono text-xs text-muted-foreground">{p.promotionCode}</p>
        </div>
      ),
    },
    {
      key: "kind",
      header: "Loại",
      cell: (p) => (
        <div className="flex flex-col items-start gap-1">
          <Badge>{p.isUserAppliedPromotion ? "Cần mã (voucher / coupon)" : "Tự áp dụng"}</Badge>
          {p.needsActiveCode ? <Badge tone="warning">Chưa có mã dùng được</Badge> : null}
          <span className="text-xs text-muted-foreground">{channelLabel(p.channels)}</span>
        </div>
      ),
    },
    {
      key: "time",
      header: "Thời gian",
      cell: (p) => (
        <span className="text-xs">
          {formatDateTime(p.startedAt)} → {p.endedAt ? formatDateTime(p.endedAt) : "không giới hạn"}
        </span>
      ),
    },
    {
      key: "usage",
      header: "Lượt dùng",
      align: "right",
      cell: (p) => `${p.usedCount}${p.usageLimit ? ` / ${p.usageLimit}` : ""}`,
    },
    {
      key: "state",
      header: "Trạng thái",
      cell: (p) => <StatusBadge value={promotionState(p)} map={PROMOTION_STATE} />,
    },
    {
      key: "actions",
      header: <span className="sr-only">Thao tác</span>,
      align: "right",
      cell: (p) => (
        <Button
          size="sm"
          variant="outline"
          loading={toggle.isPending && toggle.variables?.id === p.promotionId}
          onClick={() => toggle.mutate({ id: p.promotionId, active: !p.isActive })}
        >
          {p.isActive ? "Tắt" : "Bật"}
        </Button>
      ),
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
            setQuery({ ...query, search: search.trim() || undefined, page: 1 });
          }}
        >
          <Input
            aria-label="Tìm khuyến mãi"
            placeholder="Mã, tên hoặc mô tả"
            value={search}
            onChange={(e) => setSearch(e.target.value)}
          />
          <Button type="submit" variant="outline" size="icon" aria-label="Tìm">
            <Search />
          </Button>
        </form>
        <Select
          aria-label="Trạng thái"
          className="w-36"
          value={query.active === undefined ? "" : String(query.active)}
          onChange={(e) =>
            setQuery({ ...query, active: e.target.value === "" ? undefined : e.target.value === "true", page: 1 })
          }
        >
          <option value="">Bật và tắt</option>
          <option value="true">Đang bật</option>
          <option value="false">Đang tắt</option>
        </Select>
        <Select
          aria-label="Loại"
          className="w-44"
          value={query.userApplied === undefined ? "" : String(query.userApplied)}
          onChange={(e) =>
            setQuery({ ...query, userApplied: e.target.value === "" ? undefined : e.target.value === "true", page: 1 })
          }
        >
          <option value="">Mọi loại</option>
          <option value="false">Tự áp dụng</option>
          <option value="true">Cần mã</option>
        </Select>
        <Button asChild>
          <Link href="/admin/promotions/new">
            <Plus /> Thêm khuyến mãi
          </Link>
        </Button>
      </div>
      {list.isError ? <Alert tone="danger" title={errorMessage(list.error)} /> : null}
      {toggle.isError ? <Alert tone="danger" title={errorMessage(toggle.error)} /> : null}
      <DataTable
        columns={columns}
        rows={list.data?.items}
        rowKey={(p) => p.promotionId}
        isLoading={list.isPending}
        emptyTitle="Chưa có khuyến mãi phù hợp"
      />
      {list.data ? (
        <div className="flex items-center justify-between gap-4">
          <p className="text-sm text-muted-foreground">{list.data.totalItems} khuyến mãi</p>
          <Pagination
            currentPage={list.data.currentPage}
            totalPages={list.data.totalPages}
            onPageChange={(page) => setQuery({ ...query, page })}
          />
        </div>
      ) : null}
    </div>
  );
}
