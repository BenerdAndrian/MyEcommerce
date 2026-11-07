import { PaymentStatus, type PaymentStatusValue } from "@/features/orders/payment-status";
import { LabelStatus } from "@/features/fulfillment/packing-status";
import {
  AfterSaleType,
  InspectionStatus,
  RequestStatus,
  ReturnMethod,
  type AfterSaleTypeValue,
  type InspectionStatusValue,
  type RequestStatusValue,
  type ReturnMethodValue,
} from "@/features/after-sales/after-sale-rules";

// Đổi / trả phía quản trị: tab danh sách, lý do kiểm hàng không đạt, nút nào hiện ở từng bước.
// Chỉ quyết định hiển thị; backend kiểm lại mọi điều kiện (AfterSaleService / AfterSaleLogisticsService).

// Tab danh sách → ?Statuses= của GET api/after-sales (rỗng = tất cả)
export const ADMIN_AFTER_SALE_TABS = [
  { key: "pending", label: "Chờ duyệt", statuses: [RequestStatus.Pending] },
  { key: "open", label: "Đang xử lý", statuses: [RequestStatus.Approved] },
  {
    key: "closed",
    label: "Đã đóng",
    statuses: [
      RequestStatus.Completed,
      RequestStatus.Declined,
      RequestStatus.Cancelled,
      RequestStatus.ClosedNotReturned,
    ],
  },
  { key: "all", label: "Tất cả", statuses: [] as RequestStatusValue[] },
] as const;
export type AdminAfterSaleTab = (typeof ADMIN_AFTER_SALE_TABS)[number]["key"];

export function tabStatuses(key: string | null): { key: AdminAfterSaleTab; statuses: readonly RequestStatusValue[] } {
  const tab = ADMIN_AFTER_SALE_TABS.find((item) => item.key === key) ?? ADMIN_AFTER_SALE_TABS[0];
  return { key: tab.key, statuses: tab.statuses };
}

// AfterSaleShipmentPurpose
export const ShipmentPurpose = { Return: 1, Replacement: 2, SendBack: 3 } as const;
export const ADMIN_SHIPMENT_PURPOSE: Record<number, string> = {
  1: "Khách gửi trả về kho",
  2: "Gửi hàng đổi cho khách",
  3: "Gửi trả lại hàng không đạt",
};

// PaymentPurpose của khoản thu after-sale (nhãn phía shop)
export const AfterSalePaymentPurpose = { SendBackShipping: 2 } as const;
export const ADMIN_PAYMENT_PURPOSE: Record<number, string> = {
  1: "Chênh lệch giá hàng đổi",
  2: "Phí gửi trả lại hàng không đạt",
  3: "Khách trả trước phần chênh phí gửi trả",
  4: "Phần bù phí gửi hàng đổi",
  5: "Khoản thu đổi hàng (chênh lệch + phí gửi)",
};

// InspectionReason khi kiểm hàng KHÔNG đạt (bỏ None / "đạt" / "đúng lý do khách nêu")
export const INSPECTION_REJECT_REASONS = [
  { value: 2, label: "Khách làm hư hỏng" },
  { value: 3, label: "Hàng đã qua sử dụng" },
  { value: 4, label: "Thiếu phụ kiện" },
  { value: 5, label: "Thiếu bộ phận" },
  { value: 6, label: "Gửi trả sai sản phẩm" },
  { value: 7, label: "Không đúng mô tả khách nêu" },
  { value: 8, label: "Ngoài chính sách đổi / trả" },
  { value: 9, label: "Lý do khác" },
] as const;

export function inspectionReasonLabel(value: number | null | undefined): string | null {
  return INSPECTION_REJECT_REASONS.find((item) => item.value === value)?.label ?? null;
}

// Giới hạn chữ theo DTO backend
export const NOTE_MAX = 500;
export const ADDON_REFUND_REASON_MAX = 400; // ReasonPurposes.MaxLength(AddOnRefund) của backend
export const NOTE_MIN = 3; // gia hạn / ghi nhận bàn giao / đóng yêu cầu bắt buộc ≥ 3 ký tự
export const HANDOVER_EXTRA_DAYS_MAX = 30;

export type AdminActionInput = {
  // Admin quyết định (duyệt, bàn giao, đóng, báo phí, hoàn add-on, hủy nhãn, duyệt phí vượt); nhân viên kho chỉ vận hành
  // (vận đơn trả, nhận hàng, kiểm hàng, gửi hàng đổi / gửi trả lại) — cùng phân quyền của AfterSalesController
  isAdmin: boolean;
  type: AfterSaleTypeValue;
  status: RequestStatusValue;
  inspectionStatus: InspectionStatusValue;
  returnMethod: ReturnMethodValue;
  receivingWarehouseId: number | null;
  returnHandedOverAt: string | null;
  returnReceivedAt: string | null;
  sendBackShippingAmount: number | null;
  shipments: { purpose: number; status: number }[];
  payments: { purpose: number; status: PaymentStatusValue }[];
};

const CANCELLED_SHIPMENT = 11;
const live = (input: AdminActionInput, purpose: number) =>
  input.shipments.some((s) => s.purpose === purpose && s.status !== CANCELLED_SHIPMENT);

// Nút của Admin / kho ở chi tiết yêu cầu, theo đúng thứ tự luồng:
// duyệt → (vận đơn trả) → bàn giao → nhận hàng → kiểm hàng → đạt: hàng đổi / hoàn tiền; không đạt: báo phí → gửi trả lại
export function adminAfterSaleActions(input: AdminActionInput) {
  const approved = input.status === RequestStatus.Approved;
  const received = input.returnReceivedAt !== null;
  const inspected = input.inspectionStatus !== InspectionStatus.Pending;
  const rejected = input.inspectionStatus === InspectionStatus.Rejected;
  const passed = input.inspectionStatus === InspectionStatus.Approved;
  const awaitingReturn = approved && !received;
  const inStore = input.returnMethod === ReturnMethod.InStore;
  const pendingPayment = input.payments.some((p) => p.status === PaymentStatus.Pending);
  const sendBackPaid = input.payments.some(
    (p) => p.purpose === AfterSalePaymentPurpose.SendBackShipping && p.status === PaymentStatus.Paid,
  );

  const admin = input.isAdmin;
  return {
    review: admin && input.status === RequestStatus.Pending,
    // Chỉ khi hãng tới lấy (tự gửi: khách tự lo; mang tới cửa hàng: không có vận đơn)
    prepareReturnShipment:
      awaitingReturn && input.returnMethod === ReturnMethod.Carrier && !live(input, ShipmentPurpose.Return),
    handover: admin && awaitingReturn && !inStore && input.returnHandedOverAt === null,
    receive: awaitingReturn && !inStore && input.receivingWarehouseId !== null,
    closeNotReturned: admin && awaitingReturn,
    inspect: approved && received && !inspected,
    replacement:
      approved &&
      passed &&
      input.type === AfterSaleType.Exchange &&
      !pendingPayment &&
      !live(input, ShipmentPurpose.Replacement),
    quoteSendBack: admin && approved && rejected && input.sendBackShippingAmount === null,
    sendBack: approved && rejected && sendBackPaid && !live(input, ShipmentPurpose.SendBack),
    // Hoàn phí dịch vụ kèm theo: Admin quyết sau khi kiểm hàng đạt
    addOnRefunds: admin && passed,
    // Ghi bù nghĩa vụ hoàn tiền (idempotent) khi trả hàng đã đạt kiểm định
    refundObligation: admin && passed && input.type === AfterSaleType.Return,
  };
}

// Hủy nhãn (chỉ Admin): đã mua và hãng chưa lấy hàng (OrderWarehouseShipmentStatus ≤ Đã mua nhãn)
export function canVoidLabel(shipment: { status: number; labelPurchaseStatus: number }, isAdmin: boolean): boolean {
  return isAdmin && shipment.labelPurchaseStatus === LabelStatus.Purchased && shipment.status <= 2;
}

// Nhãn ô ghi chú ở các bước đổi / trả: ghi rõ khi khách đọc được (ghi chú xử lý, ghi chú kiểm hàng) và khi được bỏ trống
export function noteLabel(options: { customerVisible: boolean; optional: boolean }): string {
  const parts = [options.customerVisible ? "khách thấy" : null, options.optional ? "không bắt buộc" : null].filter(
    Boolean,
  );
  return parts.length ? `Ghi chú (${parts.join(", ")})` : "Ghi chú";
}

// Lý do "Trả hàng" của khoản hoàn (PaymentRefundReason.AfterSaleReturn)
export const RETURN_REFUND_REASON = 4;

// Nút "Ghi bù khoản hoàn": chỉ khi được phép (Admin, trả hàng đã đạt kiểm định) và danh sách khoản hoàn của yêu cầu đã tải
// mà chưa có khoản hoàn trả hàng nào (backend vẫn idempotent; ẩn để Admin không bị mời ghi lại khoản đã có)
export function needsRefundBackfill(allowed: boolean, refunds: readonly { reason: number }[] | undefined): boolean {
  return allowed && refunds !== undefined && !refunds.some((refund) => refund.reason === RETURN_REFUND_REASON);
}
