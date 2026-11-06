import { describe, expect, it } from "vitest";
import { recipientBlocker, refundsFor, type CustomerRefund } from "./order-refunds";

describe("recipientBlocker", () => {
  const ok = { bankName: "Vietcombank", accountNumber: "0123 456 789", accountName: "NGUYEN VAN AN" };
  it("đủ ngân hàng + số TK 6–30 chữ số + tên → gửi được", () => {
    expect(recipientBlocker(ok)).toBeNull();
  });
  it("thiếu trường / số TK có chữ / quá ngắn → chặn", () => {
    expect(recipientBlocker({ ...ok, bankName: " " })).toMatch(/Nhập ngân hàng/);
    expect(recipientBlocker({ ...ok, accountNumber: "12AB34" })).toMatch(/chữ số/);
    expect(recipientBlocker({ ...ok, accountNumber: "123" })).toMatch(/chữ số/);
  });
});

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
