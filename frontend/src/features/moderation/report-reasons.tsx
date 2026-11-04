"use client";
import { Alert, Badge } from "@/components/ui/feedback";
import { Button } from "@/components/ui/button";
import { EntityManager, type FieldSpec } from "@/features/catalog-admin/entity-manager";
import { REPORT_TARGETS } from "@/features/reports/report-rules";
import { errorMessage } from "@/lib/api/errors";
import { useAdminReportReasons, useReportReasonAction, type ReasonInput } from "./moderation-api";

const FIELDS: FieldSpec[] = [
  {
    name: "reportTargetId",
    label: "Đối tượng",
    max: 1,
    required: true,
    choices: Object.entries(REPORT_TARGETS).map(([value, label]) => ({ value, label })),
  },
  { name: "reportTitle", label: "Tiêu đề", max: 200, required: true },
  { name: "message", label: "Mô tả lý do", max: 1000, required: true, multiline: true },
  { name: "sortOrder", label: "Thứ tự", max: 5, required: true, hint: "Số nguyên từ 0 đến 10.000; số nhỏ hiện trước." },
  {
    name: "isActive",
    label: "Trạng thái",
    max: 5,
    required: true,
    choices: [
      { value: "true", label: "Đang dùng" },
      { value: "false", label: "Đã tắt" },
    ],
  },
];
export function reasonPayload(values: Record<string, string>): ReasonInput {
  const sortOrder = Number(values.sortOrder);
  if (!values.sortOrder?.trim() || !Number.isInteger(sortOrder) || sortOrder < 0 || sortOrder > 10000)
    throw new Error("Thứ tự phải là số nguyên từ 0 đến 10.000.");
  const reportTargetId = Number(values.reportTargetId);
  if (!Object.hasOwn(REPORT_TARGETS, reportTargetId)) throw new Error("Hãy chọn đối tượng báo cáo.");
  return {
    reportTargetId,
    reportTitle: values.reportTitle.trim(),
    message: values.message.trim(),
    sortOrder,
    isActive: values.isActive === "true",
  };
}
export function ReportReasons() {
  const reasons = useAdminReportReasons();
  const action = useReportReasonAction();
  return (
    <div className="space-y-4">
      <Alert title="Giữ lịch sử báo cáo">
        Lý do đã được sử dụng chỉ nên tắt. Sửa chữ sẽ đổi cách hiển thị của báo cáo cũ; đổi ý nghĩa thì tạo lý do mới.
      </Alert>
      {action.isError ? <Alert tone="danger" title={errorMessage(action.error)} /> : null}
      <EntityManager
        noun="lý do báo cáo"
        rows={reasons.data}
        isLoading={reasons.isPending}
        error={reasons.error}
        rowKey={(r) => r.reportReasonTemplateId}
        fields={FIELDS}
        columns={[
          {
            key: "title",
            header: "Lý do",
            cell: (r) => (
              <div className="min-w-48">
                <p className="font-medium">{r.reportTitle}</p>
                <p className="max-w-md whitespace-pre-wrap break-words text-muted-foreground">{r.message}</p>
              </div>
            ),
          },
          { key: "target", header: "Đối tượng", cell: (r) => REPORT_TARGETS[r.reportTargetId] },
          { key: "sort", header: "Thứ tự", cell: (r) => r.sortOrder },
          {
            key: "active",
            header: "Trạng thái",
            cell: (r) => <Badge tone={r.isActive ? "success" : "neutral"}>{r.isActive ? "Đang dùng" : "Đã tắt"}</Badge>,
          },
        ]}
        toValues={(r) => ({
          reportTargetId: String(r.reportTargetId),
          reportTitle: r.reportTitle,
          message: r.message,
          sortOrder: String(r.sortOrder),
          isActive: String(r.isActive),
        })}
        onSave={(values, editing) =>
          action.mutateAsync({ kind: "save", id: editing?.reportReasonTemplateId, body: reasonPayload(values) })
        }
        onDelete={(r) => action.mutateAsync({ kind: "delete", id: r.reportReasonTemplateId })}
        rowActions={(r) => (
          <Button
            variant="ghost"
            size="sm"
            disabled={action.isPending}
            onClick={() =>
              action.mutate({ kind: r.isActive ? "deactivate" : "activate", id: r.reportReasonTemplateId })
            }
          >
            {r.isActive ? "Tắt" : "Bật"}
          </Button>
        )}
      />
    </div>
  );
}
