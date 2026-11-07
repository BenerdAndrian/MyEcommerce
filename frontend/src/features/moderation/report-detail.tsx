"use client";
import Link from "next/link";
import { useState } from "react";
import { ConfirmButton } from "@/components/common/confirm-button";
import { StatusBadge } from "@/components/common/data-display";
import { Alert, Skeleton } from "@/components/ui/feedback";
import { Textarea } from "@/components/ui/input";
import { useReport, useReportAction, type Report } from "@/features/reports/reports-api";
import { REPORT_STATUS, REPORT_TARGETS, acceptanceEffect, canResolveReport } from "@/features/reports/report-rules";
import { errorMessage } from "@/lib/api/errors";
import { formatDateTime, formatUserName } from "@/lib/format";
import { CommentPreview } from "./comment-moderation";

export function ReportDetail({ id }: { id: number }) {
  const report = useReport(id);
  if (report.isPending) return <Skeleton className="h-48" />;
  if (report.isError) return <Alert tone="danger" title={errorMessage(report.error)} />;
  const row = report.data;
  return (
    <div className="space-y-5 text-sm">
      <Link className="underline" href="/admin/reports">
        ← Danh sách báo cáo
      </Link>
      <div className="flex flex-wrap gap-3">
        <strong>
          {REPORT_TARGETS[row.targetType]} #{row.targetId}
        </strong>
        <StatusBadge value={row.status} map={REPORT_STATUS} />
        <span>{formatDateTime(row.createdAt)}</span>
      </div>
      {row.targetType === 1 ? (
        <CommentPreview id={row.targetId} />
      ) : row.targetType === 2 ? (
        <Link className="underline" href={`/admin/products/${row.targetId}`}>
          Xem sản phẩm bị báo cáo
        </Link>
      ) : (
        <Alert title={`Tin nhắn hỗ trợ #${row.targetId}`}>Cần kiểm tra hội thoại tương ứng trước khi quyết định.</Alert>
      )}
      <section className="space-y-3">
        <h2 className="text-lg font-semibold">Người báo cáo ({row.reporterCount})</h2>
        {row.reporters.map((r) => (
          <article key={r.userId} className="space-y-2 rounded-xl border border-border bg-card p-4">
            <p>
              <Link className="font-medium underline" href={`/admin/users/${r.userId}`}>
                {r.userName}
              </Link>{" "}
              · {formatDateTime(r.createdAt)}
            </p>
            {r.reasonTitle ? <p className="font-medium">{r.reasonTitle}</p> : null}
            <p className="whitespace-pre-wrap break-words">{r.note || "Không có ghi chú thêm."}</p>
          </article>
        ))}
      </section>
      <ReportResolution key={`${row.reportId}:${row.status}`} report={row} />
    </div>
  );
}

export function ReportResolution({ report }: { report: Report }) {
  const action = useReportAction();
  const [note, setNote] = useState("");
  if (!canResolveReport(report.status))
    return (
      <div className="space-y-2 rounded-xl bg-muted p-4">
        <p>
          Đã xử lý {formatDateTime(report.resolvedAt)}
          {report.resolvedByUserId
            ? ` · Nhân viên ${formatUserName(report.resolvedByUserName, report.resolvedByUserId)}`
            : ""}
        </p>
        <p className="whitespace-pre-wrap break-words">{report.resolutionNote || "Không có ghi chú xử lý."}</p>
      </div>
    );
  return (
    <section className="space-y-3 rounded-2xl border border-border bg-card p-4">
      <h2 className="text-lg font-semibold">Kết quả kiểm tra</h2>
      <p>{acceptanceEffect(report.targetType)}</p>
      <Textarea
        aria-label="Ghi chú xử lý"
        placeholder="Ghi chú xử lý (người báo cáo sẽ thấy)"
        maxLength={1000}
        value={note}
        onChange={(e) => setNote(e.target.value)}
      />
      <div className="flex flex-wrap gap-2">
        {(["accept", "reject"] as const).map((kind) => (
          <ConfirmButton
            key={kind}
            disabled={action.isPending}
            loading={action.isPending}
            confirmLabel={kind === "accept" ? "Xác nhận chấp nhận" : "Xác nhận từ chối"}
            onConfirm={() => action.mutate({ id: report.reportId, kind, note })}
          >
            {kind === "accept" ? "Chấp nhận báo cáo" : "Từ chối báo cáo"}
          </ConfirmButton>
        ))}
      </div>
      {action.isError ? <Alert tone="danger" title={errorMessage(action.error)} /> : null}
    </section>
  );
}
