// Dữ liệu giỏ hàng đúng như backend trả (các endpoint này trả IActionResult nên OpenAPI chưa có kiểu).

export type CartItem = {
  cartItemID: number;
  productVariantID: number;
  productID: number;
  productName: string;
  imageUrl: string | null;
  price: number;
  quantity: number;
  subtotal: number;
  addOnAmount: number;
  // Dịch vụ kèm theo đã chọn cho dòng (giá đã tính ở backend); addOnWarning: vd. vật tư không còn đủ
  addOns: CartItemAddOn[];
  addOnWarning: string | null;
  options: { optionName: string; optionValue: string }[];
  modifiers: string[];
};

export type CartItemAddOn = {
  addOnId: number;
  choiceId: number | null;
  name: string;
  choiceLabel: string | null;
  text: string | null;
  amount: number;
};

// GET /api/products/{id}/addons?quantity=: add-on khách chọn được cho sản phẩm
export const AddOnInputType = { None: 0, Text: 1, Choice: 2 } as const;
export type ProductAddOnOption = {
  addOnId: number;
  name: string;
  description: string | null;
  price: number;
  inputType: number;
  maxTextLength: number | null;
  pricingBasis: number;
  isRefundable: boolean;
  available: boolean;
  choices: { choiceId: number; label: string; price: number }[];
};

export type AddOnSelection = { addOnId: number; choiceId?: number | null; text?: string | null };

// Kết quả POST /api/Cart/select: giá sau khuyến mại tự động cho các dòng đã chọn
export type CartCalculation = {
  items: { productVariantId: number; originalAmount: number; discountAmount: number; finalAmount: number }[];
  order: { originalAmount: number; discountAmount: number; finalAmount: number };
  totalDiscountAmount: number;
  freeShipping: boolean;
};
