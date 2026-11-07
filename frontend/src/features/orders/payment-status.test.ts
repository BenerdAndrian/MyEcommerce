import { describe, expect, it } from "vitest";
import { canRetryPayment, PaymentStatus, shouldKeepWaiting, paymentLine } from "./payment-status";

describe("payment status rules", () => {
  it("chỉ chờ tiếp khi còn Pending và chưa hết thời gian chờ", () => {
    expect(shouldKeepWaiting(PaymentStatus.Pending, 10_000, 60_000)).toBe(true);
    expect(shouldKeepWaiting(PaymentStatus.Pending, 60_000, 60_000)).toBe(false);
    expect(shouldKeepWaiting(PaymentStatus.Paid, 0, 60_000)).toBe(false);
  });

  it("thanh toán lại: online, Pending, chưa quá hạn giữ đơn", () => {
    const now = Date.UTC(2026, 10, 3, 12);
    const later = new Date(now + 60_000).toISOString();
    const earlier = new Date(now - 60_000).toISOString();
    expect(canRetryPayment(PaymentStatus.Pending, true, later, now)).toBe(true);
    expect(canRetryPayment(PaymentStatus.Pending, true, earlier, now)).toBe(false);
    expect(canRetryPayment(PaymentStatus.Pending, false, later, now)).toBe(false);
    expect(canRetryPayment(PaymentStatus.Paid, true, later, now)).toBe(false);
  });
});

describe("payment line on the customer order", () => {
  const time = (iso: string) => `T(${iso})`;

  it("shows when an online payment was made", () => {
    expect(paymentLine({ paymentMethodName: "VNPay", paymentMethodCode: "VNPAY", paidAt: "2026-11-07" }, time)).toBe(
      "VNPay · trả lúc T(2026-11-07)",
    );
    expect(paymentLine({ paymentMethodName: "VNPay", paymentMethodCode: "VNPAY", paidAt: null }, time)).toBe("VNPay");
    expect(paymentLine(null, time)).toBe("—");
  });

  it("never shows the carrier transfer time of a cash on delivery payment", () => {
    expect(
      paymentLine({ paymentMethodName: "Thanh toán khi nhận hàng (COD)", paymentMethodCode: "COD", paidAt: "2026-11-07" }, time),
    ).toBe("Thanh toán khi nhận hàng (COD) · trả tiền mặt khi nhận hàng");
  });
});
