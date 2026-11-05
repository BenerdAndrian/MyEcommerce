import type { StatusMap } from "@/components/common/data-display";
import { canRetryPayment, PaymentStatus, type PaymentStatusValue } from "./payment-status";

// Trạng thái đơn của backend (OrderFulfillmentStatus) và các hành động khách được làm, khai báo một chỗ.
// Backend vẫn kiểm lại mọi hành động; ở đây chỉ quyết định hiện nút nào để khách không bấm vào thứ chắc chắn bị từ chối.

export const OrderStatus = {
  PendingConfirmation: 0,
  Confirmed: 1,
  Packing: 2,
  PackingConfirmed: 3,
  LabelPurchased: 4,
  InTransit: 5,
  OutForDelivery: 6,
  PartiallyDelivered: 7,
  Delivered: 8,
  Completed: 9,
  PartiallyCancelled: 10,
  Cancelled: 11,
  PartiallyReturned: 12,
  Returned: 13,
  CustomerReceived: 14,
  Open: 15,
  DeliveryFailed: 16,
} as const;

export type OrderStatusValue = (typeof OrderStatus)[keyof typeof OrderStatus];

export const ORDER_STATUS: StatusMap<OrderStatusValue> = {
  0: { label: "Chờ xác nhận", tone: "warning" },
  1: { label: "Đã xác nhận", tone: "info" },
  2: { label: "Đang đóng gói", tone: "info" },
  3: { label: "Đã đóng gói", tone: "info" },
  4: { label: "Chờ lấy hàng", tone: "info" },
  5: { label: "Đang vận chuyển", tone: "info" },
  6: { label: "Đang giao", tone: "info" },
  7: { label: "Đã giao một phần", tone: "info" },
  8: { label: "Đã giao", tone: "success" },
  9: { label: "Hoàn tất", tone: "success" },
  10: { label: "Hủy một phần", tone: "neutral" },
  11: { label: "Đã hủy", tone: "neutral" },
  12: { label: "Trả hàng một phần", tone: "neutral" },
  13: { label: "Đã trả hàng", tone: "neutral" },
  14: { label: "Đã nhận hàng", tone: "success" },
  15: { label: "Đang phục vụ", tone: "info" },
  16: { label: "Giao không thành công", tone: "danger" },
};

// Các bước hiển thị trên thanh tiến trình của đơn giao tận nơi
export const ORDER_PROGRESS = [
  { label: "Đặt hàng", reachedAt: [0] },
  { label: "Xác nhận", reachedAt: [1] },
  { label: "Đóng gói", reachedAt: [2, 3, 4] },
  { label: "Vận chuyển", reachedAt: [5, 6, 7, 16] },
  { label: "Đã giao", reachedAt: [8, 14, 9] },
] as const;

// Bước hiện tại trên thanh tiến trình; -1 = đơn đã hủy / trả (không hiện tiến trình)
export function progressStep(status: OrderStatusValue): number {
  return ORDER_PROGRESS.findIndex((step) => (step.reachedAt as readonly number[]).includes(status));
}

export type OrderActionInput = {
  status: OrderStatusValue;
  paymentStatus: PaymentStatusValue;
  isOnlinePayment: boolean;
  paymentExpiresAt: string | null;
  hasCancelRequest: boolean;
};

export type OrderActions = {
  // Hủy ngay (DELETE /api/Order/{id}): chờ xác nhận và chưa thanh toán
  cancelNow: boolean;
  // Gửi yêu cầu hủy (POST /api/CancelRequest/{id}/request): đã xác nhận / đã thanh toán, hàng chưa rời kho
  requestCancel: boolean;
  // Xác nhận đã nhận hàng (POST /api/Order/{id}/confirm-received): hãng báo đã giao
  confirmReceived: boolean;
  // Thanh toán lại: online, chưa thanh toán, còn hạn giữ đơn
  retryPayment: boolean;
};

const BEFORE_CARRIER: readonly number[] = [
  OrderStatus.PendingConfirmation,
  OrderStatus.Confirmed,
  OrderStatus.Packing,
  OrderStatus.PackingConfirmed,
  OrderStatus.LabelPurchased,
];

export function orderActions(input: OrderActionInput, now = Date.now()): OrderActions {
  const pendingUnpaid =
    input.status === OrderStatus.PendingConfirmation && input.paymentStatus === PaymentStatus.Pending;
  return {
    cancelNow: pendingUnpaid,
    requestCancel: !pendingUnpaid && !input.hasCancelRequest && BEFORE_CARRIER.includes(input.status),
    confirmReceived: input.status === OrderStatus.Delivered,
    retryPayment:
      input.status === OrderStatus.PendingConfirmation &&
      canRetryPayment(input.paymentStatus, input.isOnlinePayment, input.paymentExpiresAt, now),
  };
}

// Lý do hủy (CancellationReasons của backend); "Khác" bắt buộc ghi nội dung
export const CANCEL_REASONS = [
  { value: 0, label: "Đặt nhầm" },
  { value: 1, label: "Muốn đổi sản phẩm" },
  { value: 2, label: "Muốn đổi địa chỉ" },
  { value: 3, label: "Tìm được giá tốt hơn" },
  { value: 4, label: "Không còn nhu cầu" },
  { value: 5, label: "Giao hàng quá lâu" },
  { value: 6, label: "Vấn đề thanh toán" },
  { value: 7, label: "Khác" },
] as const;
export const OTHER_CANCEL_REASON = 7;

export const CANCEL_REQUEST_STATUS: StatusMap<0 | 1 | 2 | 3 | 4> = {
  0: { label: "Chờ cửa hàng duyệt", tone: "warning" },
  1: { label: "Bị từ chối", tone: "danger" },
  2: { label: "Đang xử lý", tone: "info" },
  3: { label: "Cần xử lý thêm", tone: "warning" },
  4: { label: "Đã hủy", tone: "neutral" },
};

// Trạng thái từng mốc hành trình vận chuyển (ShipmentStatus)
export const SHIPMENT_EVENT_LABELS: Record<number, string> = {
  0: "Đang đóng gói",
  1: "Đã đóng gói",
  2: "Chờ hãng đến lấy",
  3: "Hãng đã lấy hàng",
  4: "Đang vận chuyển",
  5: "Đang giao",
  6: "Đã giao",
  7: "Giao không thành công",
  8: "Đang hoàn về",
  9: "Đã hủy",
  10: "Sự cố vận chuyển",
};

// Mã trạng thái gốc của hãng trong mô tả hành trình ("GHN: picking") → tiếng Việt theo bảng mã trạng thái của GHN.
// Hãng / mã chưa có trong bảng → giữ nguyên mô tả (vd. EasyPost gửi sẵn câu mô tả).
const GHN_STATUS_TEXT: Record<string, string> = {
  ready_to_pick: "Chờ lấy hàng",
  picking: "Shipper đang tới lấy hàng",
  money_collect_picking: "Đang thu tiền người gửi",
  picked: "Đã lấy hàng",
  storing: "Hàng đang ở kho GHN",
  transporting: "Đang luân chuyển",
  sorting: "Đang phân loại",
  delivering: "Shipper đang giao hàng",
  money_collect_delivering: "Đang thu tiền người nhận",
  delivered: "Giao thành công",
  delivery_fail: "Giao không thành công",
  waiting_to_return: "Chờ hoàn về",
  return: "Hoàn hàng",
  return_transporting: "Đang luân chuyển hàng hoàn",
  return_sorting: "Đang phân loại hàng hoàn",
  returning: "Đang hoàn hàng",
  return_fail: "Hoàn hàng không thành công",
  returned: "Đã hoàn về",
  cancel: "Đã hủy đơn",
  exception: "Sự cố, đang xử lý",
  damage: "Hàng bị hư hỏng",
  lost: "Hàng thất lạc",
  scrap: "Hàng bị tiêu hủy",
};

export function carrierStatusText(description: string | null | undefined): string | null {
  if (!description) return null;
  const match = /^GHN:\s*(\S+)$/.exec(description.trim());
  if (!match) return description;
  const text = GHN_STATUS_TEXT[match[1]];
  return text ? `GHN · ${text}` : description;
}

// Hành trình hãng tự cập nhật (chưa có realtime: hỏi lại định kỳ) tới khi kiện tới trạng thái cuối
// (ShipmentStatus Delivered 6, Returned 8, Cancelled 9). Chưa có mốc nào = đang chờ hãng → vẫn hỏi lại.
export const TRACKING_REFRESH_MS = 60_000;
const FINAL_TRACKING_STATUSES = new Set([6, 8, 9]);

export function trackingIsLive(eventsNewestFirst: readonly { status: number }[] | undefined): boolean {
  const latest = eventsNewestFirst?.[0];
  return latest === undefined || !FINAL_TRACKING_STATUSES.has(latest.status);
}
