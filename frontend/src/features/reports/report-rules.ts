import type { StatusMap } from "@/components/common/data-display";

// Giá trị enum đã lưu của backend: 1/2/3 là trạng thái cũ, không được đánh số lại.
export const REPORT_STATUS: StatusMap<number> = {
  0: { label: "Chờ xử lý", tone: "warning" },
  1: { label: "Đã xác nhận", tone: "info" },
  2: { label: "Đang xử lý", tone: "info" },
  3: { label: "Đã hoàn tất", tone: "neutral" },
  4: { label: "Chấp nhận", tone: "success" },
  5: { label: "Từ chối", tone: "danger" },
};
export const REPORT_TARGETS: Record<number, string> = { 1: "Bình luận", 2: "Sản phẩm", 3: "Tin nhắn hỗ trợ" };
export const canResolveReport = (status: number) => [0, 1, 2].includes(status);
export const canWithdrawReport = (status: number) => status === 0;
export function acceptanceEffect(target: number) {
  if (target === 1) return "Bình luận sẽ bị ẩn. Nếu là bình luận gốc, cả luồng trả lời cũng bị ẩn khỏi trang sản phẩm.";
  if (target === 3) return "Tin nhắn và tệp đính kèm sẽ bị ẩn khỏi hội thoại.";
  return "Báo cáo được ghi nhận; sản phẩm vẫn giữ trạng thái hiện tại. Bạn có thể xử lý sản phẩm ở trang quản lý.";
}
export function reportPayload(targetType: 1 | 2 | 3, targetId: number, reason: string, note: string) {
  if (!reason && !note.trim()) throw new Error("Hãy chọn lý do hoặc mô tả vấn đề.");
  if (note.trim().length > 1000) throw new Error("Mô tả tối đa 1.000 ký tự.");
  return {
    targetType,
    targetId,
    reportReasonTemplateId: reason ? Number(reason) : undefined,
    data: note.trim() || undefined,
  };
}
export type ReportQuery = { status?: number; target?: number; search?: string; page: number };
export function parseReportQuery(params: { get(name: string): string | null }): ReportQuery {
  const raw = params.get("status");
  const target = Number(params.get("target"));
  const page = Number(params.get("page"));
  return {
    status:
      raw === "all" ? undefined : raw !== null && raw !== "" && Object.hasOwn(REPORT_STATUS, raw) ? Number(raw) : 0,
    target: Object.hasOwn(REPORT_TARGETS, target) ? target : undefined,
    search: params.get("q")?.trim().slice(0, 100) || undefined,
    page: Number.isSafeInteger(page) && page > 0 ? page : 1,
  };
}
export function reportsHref(query: ReportQuery, patch: Partial<ReportQuery>) {
  const next = { ...query, ...patch, page: patch.page ?? 1 };
  const params = new URLSearchParams();
  if (next.status !== 0) params.set("status", next.status === undefined ? "all" : String(next.status));
  if (next.target) params.set("target", String(next.target));
  if (next.search) params.set("q", next.search);
  if (next.page > 1) params.set("page", String(next.page));
  return `/admin/reports${params.size ? `?${params}` : ""}`;
}
