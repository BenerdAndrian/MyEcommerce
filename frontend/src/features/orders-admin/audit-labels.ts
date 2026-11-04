import { ORDER_STATUS, OrderStatus } from "@/features/orders/order-status";
import { PAYMENT_STATUS, PaymentStatus } from "@/features/orders/payment-status";
import { formatMoney } from "@/lib/format";

// Nhật ký đơn (OrderAudit.Tracked của backend): tên trường kỹ thuật → nhãn; giá trị enum là tên tiếng Anh → nhãn trạng thái;
// số tiền → định dạng tiền. Trường lạ giữ nguyên để không mất thông tin.
const FIELD_LABEL: Record<string, string> = {
  created: "Tạo đơn (tổng tiền)",
  status: "Trạng thái đơn",
  payment: "Thanh toán",
  returnStatus: "Đổi / trả",
  total: "Tổng tiền",
  discount: "Giảm giá",
  shippingFee: "Phí vận chuyển",
  loyaltyDiscount: "Giảm bằng điểm",
};

const MONEY_FIELDS = new Set(["created", "total", "discount", "shippingFee", "loyaltyDiscount"]);

export function auditFieldLabel(field: string): string {
  return FIELD_LABEL[field] ?? field;
}

export function auditValueText(field: string, value: string | null): string {
  if (value === null || value === "") return "—";
  if (MONEY_FIELDS.has(field) && Number.isFinite(Number(value))) return formatMoney(Number(value));
  if (field === "status" && value in OrderStatus)
    return ORDER_STATUS[OrderStatus[value as keyof typeof OrderStatus]].label;
  if (field === "payment" && value in PaymentStatus)
    return PAYMENT_STATUS[PaymentStatus[value as keyof typeof PaymentStatus]].label;
  return value;
}
