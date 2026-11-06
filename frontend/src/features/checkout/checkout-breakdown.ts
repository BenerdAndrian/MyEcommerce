import { SHIPPING_METHOD_LABELS, type CheckoutSession } from "./types";

// Bảng tính chi tiết của phiên checkout, chỉ SẮP XẾP lại số backend đã tính (không tự tính giá):
// từng dòng hàng, phí vận chuyển theo từng sản phẩm / kho gửi, các khoản giảm và tổng tiết kiệm.
export type ShippingLine = { label: string; detail: string; fee: number };

export type CheckoutBreakdown = {
  itemCount: number;
  lines: { lineId: number; name: string; quantity: number; amount: number; discount: number }[];
  itemsSubtotal: number;
  addOnAmount: number;
  // Chi tiết phí ship theo dòng; rỗng khi tổng các dòng không khớp tổng backend (khi đó chỉ hiện tổng)
  shippingLines: ShippingLine[];
  shippingFee: number;
  shippingDiscount: number;
  promotionDiscount: number;
  promotionNames: string[];
  loyaltyDiscount: number;
  loyaltyPoints: number;
  // Phí thu hộ (COD) khách trả, đã nằm trong total
  codFee: number;
  savings: number;
  total: number;
};

export function buildCheckoutBreakdown(session: CheckoutSession): CheckoutBreakdown {
  const shippingLines = session.checkoutItems.flatMap((item): ShippingLine[] => {
    const plan = session.shipments.find((entry) => entry.productVariantId === item.productVariantId);
    const selected = plan?.shippingMethods.find((method) => method.isSelected);
    if (!plan || !selected) return [];
    const warehouses = [...new Set(plan.shipments.map((shipment) => shipment.warehouseName))];
    return [
      {
        label: item.productName,
        detail: [
          SHIPPING_METHOD_LABELS[selected.method] ?? "Giao hàng",
          warehouses.length > 0 ? `từ ${warehouses.join(", ")}` : null,
        ]
          .filter(Boolean)
          .join(" · "),
        fee: selected.totalShippingFee,
      },
    ];
  });
  // Cùng một biến thể ở nhiều dòng dùng chung một kế hoạch giao → chỉ tính một lần
  const uniqueShipping = shippingLines.filter(
    (line, index) => shippingLines.findIndex((other) => other.label === line.label) === index,
  );
  const shippingSum = uniqueShipping.reduce((sum, line) => sum + line.fee, 0);

  const promotionNames = [
    ...new Set([
      ...(session.promotions ?? []).map((promotion) => promotion.promotionName),
      ...session.checkoutItems.flatMap((item) => (item.promotions ?? []).map((promotion) => promotion.promotionName)),
    ]),
  ];

  return {
    itemCount: session.checkoutItems.reduce((sum, item) => sum + item.quantity, 0),
    lines: session.checkoutItems.map((item) => ({
      lineId: item.lineId,
      name: item.productName,
      quantity: item.quantity,
      amount: item.subTotal,
      discount: item.discountAmount ?? 0,
    })),
    itemsSubtotal: session.totalOrderSubtotal,
    addOnAmount: session.addOnAmount,
    shippingLines: Math.abs(shippingSum - session.totalShippingFee) < 1 && uniqueShipping.length > 0 ? uniqueShipping : [],
    shippingFee: session.totalShippingFee,
    shippingDiscount: session.discountShippingFee,
    promotionDiscount: session.discountOnTotal,
    promotionNames,
    loyaltyDiscount: session.loyaltyDiscountAmount,
    loyaltyPoints: session.loyaltyPointsUsed,
    savings: session.discountShippingFee + session.discountOnTotal + session.loyaltyDiscountAmount,
    // Phí thu hộ khách trả khi chọn thanh toán khi nhận hàng (đã nằm trong tổng)
    codFee: session.codFeeAmount ?? 0,
    total: session.totalPromotionAppliedOrderPrice,
  };
}
