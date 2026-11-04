import type { StatusMap } from "@/components/common/data-display";

// Khoản hoàn tiền phía quản trị (PaymentRefund): trạng thái, lý do, nút theo trạng thái.
// Luồng: Chờ duyệt → Đã duyệt (chưa có tiền đi) → gửi cổng (VNPay) hoặc hoàn tay rồi xác nhận kèm mã → Hoàn tất.
// Backend giữ máy trạng thái (PaymentRefundStateMachine); ở đây chỉ quyết định hiện nút.

export const RefundStatus = {
  Pending: 0,
  Completed: 1,
  Approved: 2,
  SubmittedToProvider: 3,
  ProviderAccepted: 4,
  Failed: 5,
  Cancelled: 6,
} as const;

export const ADMIN_REFUND_STATUS: StatusMap<number> = {
  0: { label: "Chờ duyệt", tone: "warning" },
  1: { label: "Đã hoàn", tone: "success" },
  2: { label: "Đã duyệt — chưa chuyển tiền", tone: "info" },
  3: { label: "Đã gửi cổng", tone: "info" },
  4: { label: "Cổng đã nhận lệnh", tone: "info" },
  5: { label: "Thất bại", tone: "danger" },
  6: { label: "Đã hủy", tone: "neutral" },
};

// PaymentRefundReason (đủ mọi giá trị của backend; thêm lý do mới ở backend → thêm một dòng ở đây)
export const REFUND_REASON_LABEL: Record<number, string> = {
  0: "Hủy đơn đã thanh toán",
  1: "Tiền về sau khi đơn đã hủy",
  2: "Thanh toán trùng",
  3: "Số tiền thanh toán cũ (tổng đơn đã đổi)",
  4: "Trả hàng",
  5: "Chênh lệch đổi hàng",
  6: "Phí dịch vụ kèm theo",
  7: "Hủy dòng tại quầy",
  8: "Cọc đặt bàn trừ vào hóa đơn",
  9: "Trả lại cọc đặt bàn",
  10: "Hoàn phần chia đều đã trả",
  11: "Giao hàng thất bại",
  12: "Hoàn phí gửi trả khách trả trước",
  13: "Phí gửi hàng đổi trả dư",
};

export function refundReasonText(reason: number): string {
  return REFUND_REASON_LABEL[reason] ?? `Lý do ${reason}`;
}

// Tab danh sách → ?status= (một trạng thái; "open" lọc ở trình duyệt vì backend nhận một giá trị)
export const REFUND_TABS = [
  { key: "open", label: "Cần xử lý", statuses: [0, 2, 3, 4, 5] },
  { key: "pending", label: "Chờ duyệt", statuses: [0] },
  { key: "approved", label: "Chờ chuyển tiền", statuses: [2] },
  { key: "failed", label: "Thất bại", statuses: [5] },
  { key: "completed", label: "Đã hoàn", statuses: [1] },
  { key: "all", label: "Tất cả", statuses: [] as number[] },
] as const;
export type RefundTab = (typeof REFUND_TABS)[number]["key"];

export function refundTab(key: string | null) {
  return REFUND_TABS.find((tab) => tab.key === key) ?? REFUND_TABS[0];
}

export const REFUND_NOTE_MAX = 500;

// Nút theo trạng thái. Đã gửi cổng mà chưa có kết quả: chỉ đối soát (không đánh thất bại tay → tránh hoàn hai lần).
export function refundActions(refund: { status: number; providerRequestId: string | null }) {
  const s = refund.status;
  const awaitingProvider = refund.providerRequestId !== null && (s === RefundStatus.SubmittedToProvider || s === RefundStatus.ProviderAccepted);
  return {
    approve: s === RefundStatus.Pending || s === RefundStatus.Failed,
    submit: s === RefundStatus.Approved,
    complete:
      s === RefundStatus.Approved || s === RefundStatus.SubmittedToProvider || s === RefundStatus.ProviderAccepted,
    reconcile: awaitingProvider,
    fail: (s === RefundStatus.SubmittedToProvider || s === RefundStatus.ProviderAccepted) && !awaitingProvider,
    cancel: s === RefundStatus.Pending || s === RefundStatus.Approved || s === RefundStatus.Failed,
  };
}
