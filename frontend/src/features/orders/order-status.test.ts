import { describe, expect, it } from "vitest";
import { carrierStatusText, trackingIsLive, orderActions, OrderStatus, progressStep, type OrderActionInput } from "./order-status";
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

describe("carrierStatusText", () => {
  it("mã GHN → tiếng Việt; mã lạ / hãng khác giữ nguyên; rỗng → null", () => {
    expect(carrierStatusText("GHN: picking")).toBe("GHN · Shipper đang tới lấy hàng");
    expect(carrierStatusText("GHN: delivered")).toBe("GHN · Giao thành công");
    expect(carrierStatusText("GHN: new_code")).toBe("GHN: new_code");
    expect(carrierStatusText("Arrived at facility")).toBe("Arrived at facility");
    expect(carrierStatusText(null)).toBeNull();
  });
});

describe("trackingIsLive", () => {
  it("tự cập nhật tới khi mốc mới nhất là trạng thái cuối", () => {
    expect(trackingIsLive(undefined)).toBe(true);
    expect(trackingIsLive([])).toBe(true);
    expect(trackingIsLive([{ status: 2 }])).toBe(true);
    expect(trackingIsLive([{ status: 5 }, { status: 6 }])).toBe(true);
    for (const final of [6, 8, 9]) expect(trackingIsLive([{ status: final }, { status: 5 }])).toBe(false);
  });
});
