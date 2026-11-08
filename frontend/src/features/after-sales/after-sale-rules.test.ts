import { describe, expect, it } from "vitest";
import { OrderStatus } from "@/features/orders/order-status";
import {
  afterSaleActions,
  AfterSaleType,
  canRequestAfterSale,
  exchangeTargetText,
  isCustomerPaidReason,
  reasonLabel,
  RequestStatus,
  ReturnMethod,
  paymentBreakdown,
  requestAddress,
  HAND_OVER_ADDRESS_LABEL,
} from "./after-sale-rules";
import { afterSaleFormData, type NewAfterSale } from "./after-sales-api";

describe("canRequestAfterSale", () => {
  it("chỉ khi hàng đã (một phần) giao, không phải quà tặng", () => {
    expect(canRequestAfterSale(OrderStatus.Delivered, { isGift: false })).toBe(true);
    expect(canRequestAfterSale(OrderStatus.CustomerReceived, { isGift: false })).toBe(true);
    expect(canRequestAfterSale(OrderStatus.InTransit, { isGift: false })).toBe(false);
    expect(canRequestAfterSale(OrderStatus.Completed, { isGift: false })).toBe(false);
    expect(canRequestAfterSale(OrderStatus.Delivered, { isGift: true })).toBe(false);
  });
});

describe("lý do", () => {
  it("trả và đổi dùng hai enum khác nhau", () => {
    expect(reasonLabel(AfterSaleType.Return, 2)).toBe("Đổi ý, không muốn mua nữa");
    expect(reasonLabel(AfterSaleType.Exchange, 0)).toContain("Đổi ý");
    expect(reasonLabel(AfterSaleType.Return, null)).toBe("—");
  });

  it("lý do phía khách → khách chịu phí gửi trả", () => {
    expect(isCustomerPaidReason(AfterSaleType.Return, 2)).toBe(true);
    expect(isCustomerPaidReason(AfterSaleType.Return, 0)).toBe(false);
    expect(isCustomerPaidReason(AfterSaleType.Exchange, 0)).toBe(true);
    expect(isCustomerPaidReason(AfterSaleType.Exchange, 1)).toBe(false);
  });
});

describe("afterSaleActions", () => {
  const base = {
    status: RequestStatus.Approved,
    returnMethod: ReturnMethod.SelfShip,
    handedOverAt: null,
    selfShipTrackingCode: null,
    payments: [] as { status: number }[],
  };

  it("hủy chỉ khi chờ duyệt", () => {
    expect(afterSaleActions({ ...base, status: RequestStatus.Pending }).cancel).toBe(true);
    expect(afterSaleActions(base).cancel).toBe(false);
  });

  it("khai mã vận đơn: tự gửi, đã duyệt, chưa bàn giao, chưa khai", () => {
    expect(afterSaleActions(base).submitSelfShip).toBe(true);
    expect(afterSaleActions({ ...base, selfShipTrackingCode: "GHN1" }).submitSelfShip).toBe(false);
    expect(afterSaleActions({ ...base, returnMethod: ReturnMethod.Carrier }).submitSelfShip).toBe(false);
    expect(afterSaleActions({ ...base, status: RequestStatus.Pending }).submitSelfShip).toBe(false);
  });

  it("thanh toán khi còn khoản chờ trả", () => {
    expect(afterSaleActions({ ...base, payments: [{ status: 1 }] }).pay).toBe(false);
    expect(afterSaleActions({ ...base, payments: [{ status: 0 }] }).pay).toBe(true);
  });
});

describe("afterSaleFormData", () => {
  const input: NewAfterSale = {
    type: AfterSaleType.Return,
    orderId: 10,
    orderItemId: 20,
    productVariantId: 30,
    quantity: 2,
    reason: 2,
    note: "  hơi chật ",
    images: [new File(["x"], "a.jpg", { type: "image/jpeg" })],
    returnMethod: ReturnMethod.Carrier,
    pickUpAddressId: 5,
    exchangeVariantId: null,
    deliveryAddressId: null,
    payShippingDifference: true,
  };

  it("trả hàng: tên trường theo ReturnRequestModel", () => {
    const form = afterSaleFormData(input);
    expect(form.get("OrderItemId")).toBe("20");
    expect(form.get("Quantity")).toBe("2");
    expect(form.get("Note")).toBe("hơi chật");
    expect(form.get("PayShippingDifference")).toBe("true");
    expect(form.get("PickUpAddressId")).toBe("5");
    expect(form.getAll("ImageFiles")).toHaveLength(1);
    expect(form.has("ProductExchangeTo.ProductVariantId")).toBe(false);
  });

  it("đổi hàng: trường lồng ProductExchangeFrom / To, bỏ trống thì không gửi", () => {
    const form = afterSaleFormData({
      ...input,
      type: AfterSaleType.Exchange,
      exchangeVariantId: 31,
      deliveryAddressId: 6,
      returnMethod: ReturnMethod.SelfShip,
      pickUpAddressId: null,
      note: "",
    });
    expect(form.get("ProductExchangeFrom.ProductVariantId")).toBe("30");
    expect(form.get("ProductExchangeTo.ProductVariantId")).toBe("31");
    expect(form.get("ProductExchangeTo.Quantity")).toBe("2");
    expect(form.get("DeliveryAddressId")).toBe("6");
    expect(form.has("PickUpAddressId")).toBe(false);
    expect(form.has("Note")).toBe(false);
    expect(form.has("OrderItemId")).toBe(false);
  });
});

describe("exchangeTargetText", () => {
  it("tên + SKU khi backend trả, không thì mã phiên bản", () => {
    expect(exchangeTargetText({ productVariantId: 3, exchangeQuantity: 2, productName: "Áo", sku: "AO-L" })).toBe(
      "Áo (AO-L) × 2",
    );
    expect(exchangeTargetText({ productVariantId: 3, exchangeQuantity: 1, productName: null, sku: null })).toBe(
      "Phiên bản #3 × 1",
    );
  });
});

describe("paymentBreakdown", () => {
  it("tách khoản gộp đổi hàng thành chênh lệch giá + phí gửi hàng đổi; khoản một thành phần không tách", () => {
    const lines = [
      { paymentId: 9122, kind: 1, amount: 300000 },
      { paymentId: 9122, kind: 2, amount: 63650 },
      { paymentId: 9123, kind: 3, amount: 1500 },
    ];
    expect(paymentBreakdown(9122, lines)).toEqual([
      { label: "Chênh lệch giá", amount: 300000 },
      { label: "Phí gửi hàng đổi", amount: 63650 },
    ]);
    expect(paymentBreakdown(9123, lines)).toEqual([]);
    expect(paymentBreakdown(9121, lines)).toEqual([]);
  });
});

describe("requestAddress", () => {
  it("asks self-ship returns for the address the parcel is sent from", () => {
    expect(requestAddress(AfterSaleType.Return, ReturnMethod.SelfShip)).toEqual({
      needed: true,
      title: "Địa chỉ gửi hàng trả đi",
      sendsFrom: true,
      receivesExchange: false,
    });
  });

  it("uses one address for pickup and the replacement of a carrier exchange", () => {
    const address = requestAddress(AfterSaleType.Exchange, ReturnMethod.Carrier);
    expect(address).toMatchObject({ needed: true, sendsFrom: true, receivesExchange: true });
    expect(address.title).toBe("Địa chỉ lấy hàng trả và nhận hàng đổi");
  });

  it("needs no address for an in-store return", () => {
    expect(requestAddress(AfterSaleType.Return, ReturnMethod.InStore).needed).toBe(false);
    expect(requestAddress(AfterSaleType.Exchange, ReturnMethod.InStore)).toMatchObject({
      needed: true,
      sendsFrom: false,
    });
  });
});

describe("HAND_OVER_ADDRESS_LABEL", () => {
  it("does not call a self-shipped return a pickup", () => {
    expect(HAND_OVER_ADDRESS_LABEL[ReturnMethod.SelfShip]).toBe("Khách gửi từ");
    expect(HAND_OVER_ADDRESS_LABEL[ReturnMethod.Carrier]).toBe("Lấy hàng tại");
  });
});
