import type { StatusMap } from "@/components/common/data-display";
import { OrderStatus, type OrderStatusValue } from "@/features/orders/order-status";
import { PaymentStatus } from "@/features/orders/payment-status";

// Đổi / trả phía khách: enum của backend (số) + luật hiển thị, khai báo một chỗ.
// Backend vẫn kiểm mọi điều kiện (hạn, số lượng còn trả được, cờ sản phẩm…); ở đây chỉ quyết định hiện nút / ô nào.

export const AfterSaleType = { Return: 0, Exchange: 1 } as const;
export type AfterSaleTypeValue = (typeof AfterSaleType)[keyof typeof AfterSaleType];
export const AFTER_SALE_TYPE: Record<AfterSaleTypeValue, string> = { 0: "Trả hàng", 1: "Đổi hàng" };

export const RequestStatus = {
  Approved: 0,
  Declined: 1,
  Pending: 2,
  Cancelled: 3,
  ClosedNotReturned: 4,
  Completed: 5,
} as const;
export type RequestStatusValue = (typeof RequestStatus)[keyof typeof RequestStatus];
export const REQUEST_STATUS: StatusMap<RequestStatusValue> = {
  0: { label: "Đã duyệt", tone: "info" },
  1: { label: "Bị từ chối", tone: "danger" },
  2: { label: "Chờ duyệt", tone: "warning" },
  3: { label: "Đã hủy", tone: "neutral" },
  4: { label: "Đóng — không nhận được hàng", tone: "neutral" },
  5: { label: "Hoàn tất", tone: "success" },
};

export const InspectionStatus = { Pending: 0, Approved: 1, Rejected: 2 } as const;
export type InspectionStatusValue = (typeof InspectionStatus)[keyof typeof InspectionStatus];
export const INSPECTION_STATUS: StatusMap<InspectionStatusValue> = {
  0: { label: "Chưa kiểm hàng", tone: "neutral" },
  1: { label: "Kiểm hàng đạt", tone: "success" },
  2: { label: "Kiểm hàng không đạt", tone: "danger" },
};

// Lý do: trả hàng (ReturnReason) và đổi hàng (ExchangeReason) là hai enum khác nhau ở backend.
// customerPaid: lý do phía khách → khách chịu phí gửi trả (backend báo phí khi gửi yêu cầu).
export const RETURN_REASONS = [
  { value: 0, label: "Hàng bị hư hỏng", customerPaid: false },
  { value: 1, label: "Giao sai hàng", customerPaid: false },
  { value: 2, label: "Đổi ý, không muốn mua nữa", customerPaid: true },
  { value: 3, label: "Không giống hình ảnh / mô tả", customerPaid: true },
] as const;

export const EXCHANGE_REASONS = [
  { value: 0, label: "Đổi ý (đổi size / màu / mẫu khác)", customerPaid: true },
  { value: 1, label: "Hàng bị hư hỏng", customerPaid: false },
  { value: 2, label: "Giao sai hàng", customerPaid: false },
] as const;

export function reasonLabel(type: AfterSaleTypeValue, reason: number | null | undefined): string {
  const list = type === AfterSaleType.Return ? RETURN_REASONS : EXCHANGE_REASONS;
  return list.find((item) => item.value === reason)?.label ?? "—";
}

export function isCustomerPaidReason(type: AfterSaleTypeValue, reason: number): boolean {
  const list = type === AfterSaleType.Return ? RETURN_REASONS : EXCHANGE_REASONS;
  return list.find((item) => item.value === reason)?.customerPaid ?? false;
}

// Cách gửi hàng trả. Mang tới cửa hàng (InStore = 1) thuộc module cửa hàng, không mở ở bản bán online.
export const ReturnMethod = { Carrier: 0, InStore: 1, SelfShip: 2 } as const;
export type ReturnMethodValue = (typeof ReturnMethod)[keyof typeof ReturnMethod];
export const RETURN_METHODS = [
  { value: ReturnMethod.Carrier, label: "Shop gọi hãng vận chuyển tới lấy", hint: "Cần địa chỉ lấy hàng." },
  {
    value: ReturnMethod.SelfShip,
    label: "Tôi tự gửi tới kho",
    hint: "Tự chọn hãng, tự trả cước, khai mã vận đơn sau khi được duyệt. Cần địa chỉ bạn gửi đi.",
  },
] as const;

// Địa chỉ của form gửi yêu cầu: hãng tới lấy → địa chỉ lấy hàng; tự gửi → địa chỉ gửi đi (backend lưu làm nơi bàn giao);
// đổi hàng → cũng là nơi nhận hàng đổi. Một địa chỉ cho cả hai vai trò.
export function requestAddress(type: AfterSaleTypeValue, method: ReturnMethodValue) {
  const sendsFrom = method === ReturnMethod.Carrier || method === ReturnMethod.SelfShip;
  const receivesExchange = type === AfterSaleType.Exchange;
  const from = method === ReturnMethod.Carrier ? "Địa chỉ lấy hàng trả" : "Địa chỉ gửi hàng trả đi";
  const title = sendsFrom && receivesExchange ? `${from} và nhận hàng đổi` : sendsFrom ? from : "Địa chỉ nhận hàng đổi";
  return { needed: sendsFrom || receivesExchange, title, sendsFrom, receivesExchange };
}
export const RETURN_METHOD_LABEL: Record<ReturnMethodValue, string> = {
  0: "Hãng vận chuyển tới lấy",
  1: "Mang tới cửa hàng",
  2: "Tự gửi tới kho",
};
// Nhãn của địa chỉ bàn giao đã lưu trên yêu cầu (pickUpAddress) theo cách gửi trả
export const HAND_OVER_ADDRESS_LABEL: Record<ReturnMethodValue, string> = {
  0: "Lấy hàng tại",
  1: "Mang tới",
  2: "Khách gửi từ",
};

// Đơn đã (một phần) giao tới khách mới yêu cầu đổi / trả được; quà tặng không đổi / trả riêng
const AFTER_SALE_ORDER_STATUSES: readonly OrderStatusValue[] = [
  OrderStatus.PartiallyDelivered,
  OrderStatus.Delivered,
  OrderStatus.CustomerReceived,
  OrderStatus.PartiallyReturned,
];

export function canRequestAfterSale(orderStatus: OrderStatusValue, item: { isGift: boolean }): boolean {
  return !item.isGift && AFTER_SALE_ORDER_STATUSES.includes(orderStatus);
}

// Khoản khách phải trả (chênh lệch đổi hàng, phí gửi trả…) — PaymentPurpose ≠ Order
export const PAYMENT_PURPOSE_LABEL: Record<number, string> = {
  1: "Chênh lệch giá hàng đổi",
  2: "Phí gửi trả lại hàng không đạt kiểm định",
  3: "Phần chênh phí gửi trả hàng",
  4: "Phần bù phí gửi hàng đổi",
  5: "Khoản thanh toán đổi hàng",
};

export const SHIPMENT_PURPOSE_LABEL: Record<number, string> = {
  1: "Gửi trả hàng về kho",
  2: "Gửi hàng đổi tới bạn",
  3: "Gửi trả lại hàng cho bạn",
};

export type AfterSaleActionInput = {
  status: RequestStatusValue;
  returnMethod: ReturnMethodValue;
  handedOverAt: string | null;
  selfShipTrackingCode: string | null;
  payments: { status: number }[];
};

// Nút khách thấy ở chi tiết yêu cầu
export function afterSaleActions(input: AfterSaleActionInput) {
  const open = input.status === RequestStatus.Approved;
  return {
    cancel: input.status === RequestStatus.Pending,
    // Tự gửi: khai mã vận đơn sau khi được duyệt, trước khi kho ghi nhận bàn giao
    submitSelfShip:
      open && input.returnMethod === ReturnMethod.SelfShip && !input.handedOverAt && !input.selfShipTrackingCode,
    pay: open && input.payments.some((p) => p.status === PaymentStatus.Pending),
  };
}

// Hàng đổi sang: tên + SKU (backend trả từ phiên bản); thiếu thì hiện mã phiên bản
export function exchangeTargetText(item: {
  productVariantId: number;
  exchangeQuantity: number;
  productName: string | null;
  sku: string | null;
}): string {
  const name = item.productName
    ? `${item.productName}${item.sku ? ` (${item.sku})` : ""}`
    : `Phiên bản #${item.productVariantId}`;
  return `${name} × ${item.exchangeQuantity}`;
}

// AfterSaleChargeKind: thành phần của một khoản thanh toán đổi hàng
export const CHARGE_KIND_LABEL: Record<number, string> = {
  1: "Chênh lệch giá",
  2: "Phí gửi hàng đổi",
  3: "Phần bù phí gửi hàng đổi",
};

// Dòng giải thích của một khoản: chỉ hiện khi khoản gồm nhiều thành phần (một thành phần thì tên khoản đã đủ)
export function paymentBreakdown(
  paymentId: number,
  lines: readonly { paymentId: number; kind: number; amount: number }[],
): { label: string; amount: number }[] {
  const own = lines.filter((line) => line.paymentId === paymentId);
  return own.length > 1
    ? own.map((line) => ({ label: CHARGE_KIND_LABEL[line.kind] ?? "Khoản khác", amount: line.amount }))
    : [];
}
