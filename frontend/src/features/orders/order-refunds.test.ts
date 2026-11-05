import { describe, expect, it } from "vitest";
import { refundsFor, type CustomerRefund } from "./order-refunds";

const refund = (refundId: number, afterSaleId: number | null) =>
  ({
    refundId,
    afterSaleId,
    amount: 1,
    currency: "VND",
    reason: 4,
    status: 0,
    createdAt: "",
    completedAt: null,
  }) as CustomerRefund;

describe("refundsFor", () => {
  it("cả đơn khi không chọn yêu cầu, chỉ khoản của yêu cầu khi có", () => {
    const list = [refund(1, null), refund(2, 3014), refund(3, 2015)];
    expect(refundsFor(list).map((r) => r.refundId)).toEqual([1, 2, 3]);
    expect(refundsFor(list, 3014).map((r) => r.refundId)).toEqual([2]);
    expect(refundsFor(list, 999)).toEqual([]);
  });
});
