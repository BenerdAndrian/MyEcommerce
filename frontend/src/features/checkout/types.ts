import type { UserAddress } from "@/features/account/types";

// Kiểu dùng tại giao diện checkout; GET phiên có hợp đồng CheckoutResultDto trong OpenAPI.

// Kiểu giao hàng (ShippingMethodType của backend)
export const SHIPPING_METHOD_LABELS: Record<number, string> = {
  0: "Tiết kiệm",
  1: "Hỏa tốc",
  2: "Giao nhanh",
  3: "Tiêu chuẩn",
  4: "Khác",
  5: "Nhận tại cửa hàng",
};

export type ShippingMethodOption = {
  method: number;
  totalShippingFee: number;
  totalPromotionAppliedShippingFee: number;
  currency: string;
  maxDeliveryDays: number | null;
  deliveryDate: string | null;
  isSelected: boolean;
};

// Quà tặng của khuyến mại (cấp dòng hoặc cấp đơn): backend chọn phiên bản theo tồn, isAvailable = false khi hết hàng (note)
export type GiftedItem = {
  productId: number;
  productVariantId: number;
  productName: string | null;
  variantLabel: string | null;
  primaryImageUrl: string | null;
  quantity: number;
  isAvailable: boolean;
  note: string | null;
  promotionId: number;
  promotionName: string | null;
};

export type CheckoutItem = {
  lineId: number;
  productId: number;
  productVariantId: number;
  productName: string;
  sku: string;
  quantity: number;
  unitPrice: number;
  subTotal: number;
  primaryProductImage: string | null;
  discountAmount: number | null;
  // Khuyến mại áp vào dòng (tên + số giảm) và quà kèm theo
  promotions: { promotionId: number; promotionName: string; discountAmount: number }[] | null;
  checkoutItemGifted: GiftedItem[] | null;
  optionValues: { optionName: string; optionValueName: string }[];
  // Hộp đóng gói của một đơn vị (gram, cm): giải thích khối lượng tính phí vận chuyển
  packagingSpec: { weight: number; length: number; width: number; height: number } | null;
  addOns: { addOnId: number; name: string; choiceLabel: string | null; amount: number }[];
  addOnAmount: number;
  customerNote: string | null;
};

// Một lô hàng của dòng: gửi từ kho nào, bao nhiêu sản phẩm, đơn vị vận chuyển nào báo giá
export type CheckoutShipment = {
  warehouseId: number;
  warehouseName: string;
  quantity: number;
  shippingResponse: {
    rates: { method: number; providerCode: string | null; carrier: string; service: string; rate: number; currency: string }[];
  } | null;
};

export type CheckoutPaymentMethod = {
  paymentMethodId: number;
  name: string;
  code: string;
  isOnline: boolean;
  // Thanh toán khi nhận hàng
  isCod?: boolean;
  isAvailable: boolean;
  isDefault: boolean;
  // Vì sao không dùng được (COD: vượt hạn mức, kiện đi hãng không thu hộ, đã bị tắt vì không nhận hàng…)
  unavailableReason?: string | null;
};

export type CheckoutPromotion = {
  promotionId: number;
  promotionCode: string;
  promotionName: string;
  description: string | null;
};

export type CheckoutSession = {
  checkoutSessionId: string;
  userAddress: UserAddress | null;
  fulfilmentMethod: number;
  deliveryUnavailableReason: string | null;
  checkoutItems: CheckoutItem[];
  shipments: {
    productVariantId: number;
    quantity: number;
    isSplitShipment: boolean;
    shipments: CheckoutShipment[];
    shippingMethods: ShippingMethodOption[];
  }[];
  paymentMethodId: number;
  paymentMethodName: string;
  paymentMethods: CheckoutPaymentMethod[];
  totalOrderSubtotal: number;
  totalShippingFee: number;
  discountShippingFee: number;
  discountOnTotal: number;
  loyaltyDiscountAmount: number;
  // Phí thu hộ (COD) khách trả, đã cộng trong tổng; 0 = không chọn COD / shop chịu
  codFeeAmount?: number;
  loyaltyPointsUsed: number;
  shippingInsuranceSelected: boolean;
  insuredValue: number;
  addOnAmount: number;
  totalPromotionAppliedOrderPrice: number;
  promotions: CheckoutPromotion[] | null;
  // Quà cấp đơn (vd. đơn từ 300.000 ₫ tặng túi)
  orderGifted: GiftedItem[];
  isFreeShipping: boolean;
  customerNote: string | null;
};

export type PlaceOrderResult = {
  orderId: number;
  totalAmount: number;
  paymentMethodCode: string;
  paymentUrl: string | null;
  notes: string[];
};

// GET /api/Checkout/{id}/loyalty-points: lựa chọn dùng điểm của khách cho phiên này (LoyaltyRedeemRules ở backend)
export type CheckoutLoyaltyOptions = {
  enabled: boolean;
  spendablePoints: number;
  pointValue: number;
  maxRedeemPercent: number;
  minPoints: number;
  maxUsablePoints: number;
  pointsUsed: number;
  discountAmount: number;
};
