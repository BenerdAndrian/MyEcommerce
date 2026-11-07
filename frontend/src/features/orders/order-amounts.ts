// Một chỗ cho các dòng tiền của một đơn (trang khách + màn quản trị): thứ tự, nhãn, dấu; dòng 0 thì bỏ.
// Cộng các dòng = tổng đơn (backend đã gồm phí thu hộ trong tổng) — thêm khoản mới chỉ sửa ở đây.
export type OrderAmounts = {
  subTotal: number;
  addOnAmount: number;
  shippingFee: number;
  discountAmount: number;
  loyaltyDiscountAmount: number;
  codFeeAmount?: number | null;
};

export function orderAmountRows(order: OrderAmounts): [label: string, amount: number][] {
  const rows: [string, number][] = [["Tạm tính", order.subTotal]];
  if (order.addOnAmount > 0) rows.push(["Dịch vụ kèm theo", order.addOnAmount]);
  rows.push(["Phí vận chuyển", order.shippingFee]);
  if (order.discountAmount > 0) rows.push(["Giảm giá", -order.discountAmount]);
  if (order.loyaltyDiscountAmount > 0) rows.push(["Điểm thưởng", -order.loyaltyDiscountAmount]);
  if ((order.codFeeAmount ?? 0) > 0) rows.push(["Phí thu hộ", order.codFeeAmount!]);
  return rows;
}
