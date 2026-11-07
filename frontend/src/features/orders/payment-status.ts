import type { StatusMap } from "@/components/common/data-display";

// PaymentStatus của backend (một chỗ cho nhãn + màu). Chỉ IPN có chữ ký của cổng mới đổi được trạng thái này;
// trang kết quả không bao giờ tự kết luận "đã thanh toán" từ tham số trình duyệt mang về.
export const PaymentStatus = {
  Pending: 0,
  Paid: 1,
  Failed: 2,
  Refunded: 3,
  PartiallyRefunded: 4,
  Cancelled: 5,
} as const;

export type PaymentStatusValue = (typeof PaymentStatus)[keyof typeof PaymentStatus];

export const PAYMENT_STATUS: StatusMap<PaymentStatusValue> = {
  0: { label: "Chờ thanh toán", tone: "warning" },
  1: { label: "Đã thanh toán", tone: "success" },
  2: { label: "Thanh toán thất bại", tone: "danger" },
  3: { label: "Đã hoàn tiền", tone: "info" },
  4: { label: "Hoàn tiền một phần", tone: "info" },
  5: { label: "Đã hủy", tone: "neutral" },
};

// Còn nên chờ IPN không: chỉ khi đang Pending và chưa quá thời gian chờ
export function shouldKeepWaiting(status: PaymentStatusValue, waitedMs: number, maxWaitMs: number): boolean {
  return status === PaymentStatus.Pending && waitedMs < maxWaitMs;
}

// Đơn online còn tạo lại link thanh toán được: Pending và chưa quá hạn giữ đơn
export function canRetryPayment(
  status: PaymentStatusValue,
  isOnline: boolean,
  paymentExpiresAt: string | null,
  now = Date.now(),
): boolean {
  if (status !== PaymentStatus.Pending || !isOnline) return false;
  return !paymentExpiresAt || new Date(paymentExpiresAt).getTime() > now;
}

// Dòng phương thức thanh toán trên đơn của khách. COD: khách trả tiền mặt cho shipper lúc nhận hàng — ngày "đã trả" của
// payment là lúc hãng chuyển tiền về cho shop (đối soát nội bộ), không phải lúc khách trả → không hiện giờ đó cho khách.
export function paymentLine(
  payment: { paymentMethodName: string; paymentMethodCode?: string | null; paidAt: string | null } | null,
  formatTime: (iso: string) => string,
): string {
  if (!payment) return "—";
  if (payment.paymentMethodCode === "COD") return `${payment.paymentMethodName} · trả tiền mặt khi nhận hàng`;
  return payment.paidAt ? `${payment.paymentMethodName} · trả lúc ${formatTime(payment.paidAt)}` : payment.paymentMethodName;
}
