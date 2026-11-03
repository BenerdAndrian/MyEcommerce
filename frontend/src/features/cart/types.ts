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
  options: { optionName: string; optionValue: string }[];
  modifiers: string[];
};

// Kết quả POST /api/Cart/select: giá sau khuyến mại tự động cho các dòng đã chọn
export type CartCalculation = {
  items: { productVariantId: number; originalAmount: number; discountAmount: number; finalAmount: number }[];
  order: { originalAmount: number; discountAmount: number; finalAmount: number };
  totalDiscountAmount: number;
  freeShipping: boolean;
};
