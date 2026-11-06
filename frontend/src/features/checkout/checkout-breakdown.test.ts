import { describe, expect, it } from "vitest";
import { buildCheckoutBreakdown } from "./checkout-breakdown";
import type { CheckoutItem, CheckoutSession, ShippingMethodOption } from "./types";

const line = (
  lineId: number,
  productVariantId: number,
  name: string,
  quantity: number,
  unitPrice: number,
): CheckoutItem => ({
  lineId,
  productId: productVariantId,
  productVariantId,
  productName: name,
  sku: "SKU",
  quantity,
  unitPrice,
  subTotal: quantity * unitPrice,
  primaryProductImage: null,
  discountAmount: null,
  promotions: null,
  checkoutItemGifted: null,
  optionValues: [],
  packagingSpec: null,
  addOns: [],
  addOnAmount: 0,
  customerNote: null,
});

const method = (fee: number, isSelected: boolean, kind = 0): ShippingMethodOption => ({
  method: kind,
  totalShippingFee: fee,
  totalPromotionAppliedShippingFee: fee,
  currency: "VND",
  maxDeliveryDays: 3,
  deliveryDate: null,
  isSelected,
});

function session(overrides: Partial<CheckoutSession>): CheckoutSession {
  return {
    checkoutSessionId: "s",
    orderGifted: [],
    userAddress: null,
    fulfilmentMethod: 0,
    deliveryUnavailableReason: null,
    checkoutItems: [line(1, 10, "Nồi chiên", 3, 2_190_000), line(2, 20, "Ốp lưng", 1, 100_000)],
    shipments: [
      {
        productVariantId: 10,
        quantity: 3,
        isSplitShipment: false,
        shipments: [{ warehouseId: 2, warehouseName: "Kho Hà Nội", quantity: 3, shippingResponse: null }],
        shippingMethods: [method(1_180_300, true), method(1_500_000, false, 1)],
      },
      {
        productVariantId: 20,
        quantity: 1,
        isSplitShipment: false,
        shipments: [{ warehouseId: 1, warehouseName: "Kho Hồ Chí Minh", quantity: 1, shippingResponse: null }],
        shippingMethods: [method(20_000, true)],
      },
    ],
    paymentMethodId: 2,
    paymentMethodName: "VNPay",
    paymentMethods: [],
    totalOrderSubtotal: 6_670_000,
    totalShippingFee: 1_200_300,
    discountShippingFee: 20_000,
    discountOnTotal: 200_000,
    loyaltyDiscountAmount: 10_000,
    loyaltyPointsUsed: 10,
    shippingInsuranceSelected: false,
    insuredValue: 0,
    addOnAmount: 0,
    totalPromotionAppliedOrderPrice: 7_640_300,
    promotions: [{ promotionId: 1, promotionCode: "A", promotionName: "Giảm 200k", description: null }],
    isFreeShipping: false,
    customerNote: null,
    ...overrides,
  };
}

describe("buildCheckoutBreakdown", () => {
  it("hiện phí COD riêng nhưng không cộng lần hai vào tổng backend đã tính", () => {
    const b = buildCheckoutBreakdown(session({ codFeeAmount: 15_000, totalPromotionAppliedOrderPrice: 7_655_300 }));
    expect(b.codFee).toBe(15_000);
    expect(b.total).toBe(7_655_300);
    expect(b.savings).toBe(230_000);
  });

  it("phí ship tách theo sản phẩm + kho gửi khi tổng khớp backend; tiết kiệm gộp mọi khoản giảm", () => {
    const b = buildCheckoutBreakdown(session({}));
    expect(b.itemCount).toBe(4);
    expect(b.shippingLines).toEqual([
      { label: "Nồi chiên", detail: "Tiết kiệm · từ Kho Hà Nội", fee: 1_180_300 },
      { label: "Ốp lưng", detail: "Tiết kiệm · từ Kho Hồ Chí Minh", fee: 20_000 },
    ]);
    expect(b.savings).toBe(230_000);
    expect(b.codFee).toBe(0); // không chọn COD → không có phí thu hộ
    expect(b.total).toBe(7_640_300);
    expect(b.promotionNames).toEqual(["Giảm 200k"]);
  });

  it("tổng theo dòng không khớp tổng backend (vd. lô gửi chung) → chỉ hiện tổng, không tự cộng", () => {
    expect(buildCheckoutBreakdown(session({ totalShippingFee: 1_000_000 })).shippingLines).toEqual([]);
  });
});
