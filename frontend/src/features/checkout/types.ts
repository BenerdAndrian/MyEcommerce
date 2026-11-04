import type { UserAddress } from "@/features/account/types";

// Phiên checkout + kết quả đặt đơn đúng như backend trả (endpoint trả IActionResult nên OpenAPI chưa có kiểu).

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
  optionValues: { optionName: string; optionValueName: string }[];
  addOnAmount: number;
  customerNote: string | null;
};

export type CheckoutPaymentMethod = {
  paymentMethodId: number;
  name: string;
  code: string;
  isOnline: boolean;
  isAvailable: boolean;
  isDefault: boolean;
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
  shipments: { productVariantId: number; quantity: number; shippingMethods: ShippingMethodOption[] }[];
  paymentMethodId: number;
  paymentMethodName: string;
  paymentMethods: CheckoutPaymentMethod[];
  totalOrderSubtotal: number;
  totalShippingFee: number;
  discountShippingFee: number;
  discountOnTotal: number;
  loyaltyDiscountAmount: number;
  loyaltyPointsUsed: number;
  shippingInsuranceSelected: boolean;
  insuredValue: number;
  addOnAmount: number;
  totalPromotionAppliedOrderPrice: number;
  promotions: CheckoutPromotion[] | null;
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
