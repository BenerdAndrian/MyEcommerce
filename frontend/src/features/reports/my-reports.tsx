"use client";
import { useState } from "react";
import { ConfirmButton } from "@/components/common/confirm-button";
import { EmptyState, StatusBadge } from "@/components/common/data-display";
import { Pagination } from "@/components/common/pagination";
import { Alert, Skeleton } from "@/components/ui/feedback";
import { errorMessage } from "@/lib/api/errors";
import { formatDateTime } from "@/lib/format";
import { canWithdrawReport, REPORT_STATUS, REPORT_TARGETS } from "./report-rules";
import { useReportAction, useReports } from "./reports-api";

export function MyReports() {
  const [page, setPage] = useState(1);
  const reports = useReports({ page }, true);
  const action = useReportAction();
  return (
    <div className="space-y-4">
      {reports.isPending ? <Skeleton className="h-40" /> : null}
      {reports.isError ? <Alert tone="danger" title={errorMessage(reports.error)} /> : null}
      {action.isError ? <Alert tone="danger" title={errorMessage(action.error)} /> : null}
      {reports.data?.items.length === 0 ? <EmptyState title="Chưa có báo cáo ở trang này" /> : null}
      {reports.data?.items.map((row) => (
        <article key={row.reportId} className="space-y-2 rounded-2xl border border-border bg-card p-4 text-sm">
          <div className="flex flex-wrap justify-between gap-2">
            <strong>
              #{row.reportId} · {REPORT_TARGETS[row.targetType]} #{row.targetId}
            </strong>
            <StatusBadge value={row.status} map={REPORT_STATUS} />
          </div>
          <p className="text-muted-foreground">{formatDateTime(row.createdAt)}</p>
          {row.reporters.map((r) => (
            <div key={r.userId}>
              <p className="font-medium">{r.reasonTitle}</p>
              <p className="whitespace-pre-wrap break-words">{r.note}</p>
            </div>
          ))}
          {row.resolvedAt ? <p>Đã xử lý {formatDateTime(row.resolvedAt)}</p> : null}
          {row.resolutionNote ? (
            <p className="whitespace-pre-wrap break-words">Phản hồi: {row.resolutionNote}</p>
          ) : null}
          {canWithdrawReport(row.status) ? (
            <ConfirmButton
              disabled={action.isPending}
              loading={action.isPending}
              confirmLabel="Xác nhận rút"
              onConfirm={() => action.mutate({ id: row.reportId, kind: "withdraw" })}
            >
              Rút báo cáo
            </ConfirmButton>
          ) : null}
        </article>
      ))}
      {reports.data ? (
        <Pagination
          currentPage={reports.data.currentPage}
          totalPages={reports.data.totalPages}
          onPageChange={setPage}
        />
      ) : null}
    </div>
  );
}
