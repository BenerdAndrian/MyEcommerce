"use client";
import { useId, useState } from "react";
import Link from "next/link";
import { Button } from "@/components/ui/button";
import { Alert } from "@/components/ui/feedback";
import { Select, Textarea } from "@/components/ui/input";
import { useSession } from "@/features/auth/session-context";
import { useRequireLogin } from "@/features/auth/login-required";
import { ApiError, errorMessage } from "@/lib/api/errors";
import { reportPayload } from "./report-rules";
import { useFileReport, useReportReasons } from "./reports-api";

export function ReportButton({
  targetType,
  targetId,
  own = false,
}: {
  targetType: 1 | 2 | 3;
  targetId: number;
  own?: boolean;
}) {
  const { user } = useSession();
  const requireLogin = useRequireLogin();
  const [open, setOpen] = useState(false);
  const id = useId();
  // Khách chưa đăng nhập vẫn thấy nút; bấm → hộp thoại cần đăng nhập
  if (own || (user && targetType === 2 && !user.roles.includes("Customer"))) return null;
  return (
    <div className="text-sm">
      <Button
        variant="ghost"
        size="sm"
        aria-expanded={open}
        aria-controls={id}
        onClick={() => (user ? setOpen(!open) : requireLogin("Đăng nhập để gửi báo cáo vi phạm."))}
      >
        Báo cáo {targetType === 2 ? "sản phẩm" : targetType === 1 ? "bình luận" : "tin nhắn"}
      </Button>
      {open ? (
        <div id={id}>
          <ReportForm targetType={targetType} targetId={targetId} />
        </div>
      ) : null}
    </div>
  );
}
export function ReportForm({ targetType, targetId }: { targetType: 1 | 2 | 3; targetId: number }) {
  const reasons = useReportReasons(targetType);
  const action = useFileReport();
  const [reason, setReason] = useState("");
  const [note, setNote] = useState("");
  const [error, setError] = useState<string | null>(null);
  if (action.isSuccess)
    return (
      <Alert tone="success" title="Đã gửi báo cáo">
        <Link className="underline" href="/account/reports">
          Theo dõi kết quả tại Báo cáo của tôi
        </Link>
      </Alert>
    );
  return (
    <form
      className="my-2 space-y-3 rounded-xl border border-border bg-card p-4"
      onSubmit={async (e) => {
        e.preventDefault();
        setError(null);
        try {
          await action.mutateAsync(reportPayload(targetType, targetId, reason, note));
        } catch (ex) {
          setError(ex instanceof Error && !(ex instanceof ApiError) ? ex.message : errorMessage(ex));
        }
      }}
    >
      <Select
        aria-label="Lý do báo cáo"
        value={reason}
        onChange={(e) => setReason(e.target.value)}
        disabled={action.isPending}
      >
        <option value="">Tự mô tả vấn đề</option>
        {reasons.data?.map((r) => (
          <option key={r.reportReasonTemplateId} value={r.reportReasonTemplateId}>
            {r.reportTitle}
          </option>
        ))}
      </Select>
      {reason ? (
        <p className="text-muted-foreground">
          {reasons.data?.find((r) => r.reportReasonTemplateId === Number(reason))?.message}
        </p>
      ) : null}
      {reasons.isError ? (
        <Alert tone="warning" title="Không tải được lý do mẫu; bạn có thể mô tả vấn đề bên dưới." />
      ) : null}
      <Textarea
        aria-label="Mô tả báo cáo"
        placeholder="Mô tả vấn đề bạn gặp"
        maxLength={1000}
        value={note}
        onChange={(e) => setNote(e.target.value)}
        disabled={action.isPending}
      />
      {error ? <Alert tone="danger" title={error} /> : null}
      <Button type="submit" size="sm" loading={action.isPending}>
        Gửi báo cáo
      </Button>
    </form>
  );
}
