import { describe, expect, it } from "vitest";
import { orderActions, OrderStatus, progressStep, type OrderActionInput } from "./order-status";
import { PaymentStatus } from "./payment-status";

const NOW = Date.UTC(2026, 10, 3, 12);
const base: OrderActionInput = {
  status: OrderStatus.PendingConfirmation,
  paymentStatus: PaymentStatus.Pending,
  isOnlinePayment: true,
  paymentExpiresAt: new Date(NOW + 30 * 60_000).toISOString(),
  hasCancelRequest: false,
};

describe("orderActions (khớp luật hủy của backend)", () => {
  it("chờ xác nhận + chưa thanh toán: hủy ngay và thanh toán lại", () => {
    expect(orderActions(base, NOW)).toEqual({
      cancelNow: true,
      requestCancel: false,
      confirmReceived: false,
      retryPayment: true,
    });
  });

  it("đã thanh toán / đã xác nhận: gửi yêu cầu hủy thay vì hủy ngay", () => {
    expect(orderActions({ ...base, paymentStatus: PaymentStatus.Paid }, NOW)).toMatchObject({
      cancelNow: false,
      requestCancel: true,
      retryPayment: false,
    });
    expect(
      orderActions({ ...base, status: OrderStatus.Packing, paymentStatus: PaymentStatus.Paid }, NOW).requestCancel,
    ).toBe(true);
  });

  it("đã có yêu cầu hủy hoặc hàng đã rời kho: không gửi yêu cầu hủy", () => {
    expect(
      orderActions(
        { ...base, status: OrderStatus.Confirmed, paymentStatus: PaymentStatus.Paid, hasCancelRequest: true },
        NOW,
      ).requestCancel,
    ).toBe(false);
    expect(
      orderActions({ ...base, status: OrderStatus.InTransit, paymentStatus: PaymentStatus.Paid }, NOW).requestCancel,
    ).toBe(false);
  });

  it("hãng báo đã giao: chỉ xác nhận đã nhận", () => {
    expect(orderActions({ ...base, status: OrderStatus.Delivered, paymentStatus: PaymentStatus.Paid }, NOW)).toEqual({
      cancelNow: false,
      requestCancel: false,
      confirmReceived: true,
      retryPayment: false,
    });
  });
});

describe("progressStep", () => {
  it("gom trạng thái vào 5 bước, đơn hủy không có bước", () => {
    expect(progressStep(OrderStatus.PendingConfirmation)).toBe(0);
    expect(progressStep(OrderStatus.LabelPurchased)).toBe(2);
    expect(progressStep(OrderStatus.OutForDelivery)).toBe(3);
    expect(progressStep(OrderStatus.CustomerReceived)).toBe(4);
    expect(progressStep(OrderStatus.Cancelled)).toBe(-1);
  });
});
