"use client";
import Link from "next/link";
import { useRouter, useSearchParams } from "next/navigation";
import { useState } from "react";
import { EmptyState, StatusBadge } from "@/components/common/data-display";
import { Pagination } from "@/components/common/pagination";
import { Button } from "@/components/ui/button";
import { Alert, Skeleton } from "@/components/ui/feedback";
import { Input, Select } from "@/components/ui/input";
import { useReports } from "@/features/reports/reports-api";
import { REPORT_STATUS, REPORT_TARGETS, parseReportQuery, reportsHref } from "@/features/reports/report-rules";
import { errorMessage } from "@/lib/api/errors";
import { formatDateTime } from "@/lib/format";

export function ReportList() {
  const params = useSearchParams();
  const router = useRouter();
  const query = parseReportQuery(params);
  const reports = useReports(query);
  const [search, setSearch] = useState(query.search ?? "");
  const go = (patch: Parameters<typeof reportsHref>[1]) => router.replace(reportsHref(query, patch), { scroll: false });
  return (
    <div className="space-y-4">
      <div className="flex flex-wrap gap-3">
        <form
          className="flex min-w-48 flex-1 gap-2"
          onSubmit={(e) => {
            e.preventDefault();
            go({ search: search.trim() || undefined });
          }}
        >
          <Input
            aria-label="Tìm trong lời báo cáo"
            placeholder="Tìm trong lời báo cáo"
            maxLength={100}
            value={search}
            onChange={(e) => setSearch(e.target.value)}
          />
          <Button type="submit" variant="outline">
            Tìm
          </Button>
        </form>
        <Select
          className="w-auto"
          aria-label="Trạng thái báo cáo"
          value={query.status ?? "all"}
          onChange={(e) => go({ status: e.target.value === "all" ? undefined : Number(e.target.value) })}
        >
          <option value="all">Mọi trạng thái</option>
          {Object.entries(REPORT_STATUS).map(([value, status]) => (
            <option key={value} value={value}>
              {status.label}
            </option>
          ))}
        </Select>
        <Select
          className="w-auto"
          aria-label="Loại đối tượng"
          value={query.target ?? ""}
          onChange={(e) => go({ target: Number(e.target.value) || undefined })}
        >
          <option value="">Mọi đối tượng</option>
          {Object.entries(REPORT_TARGETS).map(([value, label]) => (
            <option key={value} value={value}>
              {label}
            </option>
          ))}
        </Select>
      </div>
      {reports.isError ? <Alert tone="danger" title={errorMessage(reports.error)} /> : null}
      {reports.isPending ? <Skeleton className="h-40" /> : null}
      {reports.data?.items.length === 0 ? <EmptyState title="Không có báo cáo phù hợp" /> : null}
      {reports.data?.items.map((row) => (
        <Link
          key={row.reportId}
          href={`/admin/reports/${row.reportId}`}
          className="block space-y-2 rounded-2xl border border-border bg-card p-4 text-sm hover:border-foreground"
        >
          <div className="flex flex-wrap justify-between gap-2">
            <strong>
              Báo cáo #{row.reportId} · {REPORT_TARGETS[row.targetType] ?? "Đối tượng"} #{row.targetId}
            </strong>
            <StatusBadge value={row.status} map={REPORT_STATUS} />
          </div>
          <p className="text-muted-foreground">
            {row.reporterCount} người báo cáo · {formatDateTime(row.createdAt)}
          </p>
          <p className="line-clamp-2 break-words">
            {row.reporters
              .map((r) => r.reasonTitle || r.note)
              .filter(Boolean)
              .join(" · ")}
          </p>
        </Link>
      ))}
      {reports.data ? (
        <Pagination
          currentPage={reports.data.currentPage}
          totalPages={reports.data.totalPages}
          onPageChange={(page) => go({ page })}
        />
      ) : null}
    </div>
  );
}
