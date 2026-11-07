import { describe, expect, it } from "vitest";
import { orderAmountRows } from "./order-amounts";

describe("order amount rows", () => {
  it("lists every charge so the rows add up to the order total, including the COD fee", () => {
    const rows = orderAmountRows({
      subTotal: 1_290_000,
      addOnAmount: 0,
      shippingFee: 20_900,
      discountAmount: 129_000,
      loyaltyDiscountAmount: 0,
      codFeeAmount: 10_910,
    });
    expect(rows.map(([label]) => label)).toEqual(["Tạm tính", "Phí vận chuyển", "Giảm giá", "Phí thu hộ"]);
    expect(rows.reduce((sum, [, amount]) => sum + amount, 0)).toBe(1_192_810);
  });

  it("keeps add-ons and points and drops zero lines", () => {
    const rows = orderAmountRows({ subTotal: 100, addOnAmount: 10, shippingFee: 0, discountAmount: 0, loyaltyDiscountAmount: 5 });
    expect(rows).toEqual([
      ["Tạm tính", 100],
      ["Dịch vụ kèm theo", 10],
      ["Phí vận chuyển", 0],
      ["Điểm thưởng", -5],
    ]);
  });
});
