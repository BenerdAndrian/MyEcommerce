// "Mua ngay": trang sản phẩm chuyển sang /checkout?buyNow=<biến thể>&quantity=<n>, trang thanh toán tạo phiên
// (kèm bước thêm địa chỉ nếu khách chưa có). Hàm thuần, dùng được cả phía server lẫn client.
export type BuyNowRequest = { productVariantId: number; quantity: number };

// Sai dạng → null (thanh toán giỏ như thường)
export function parseBuyNow(params: { get: (name: string) => string | null }): BuyNowRequest | null {
  const productVariantId = Number(params.get("buyNow"));
  const quantity = Number(params.get("quantity") ?? "1");
  if (!Number.isInteger(productVariantId) || productVariantId <= 0) return null;
  if (!Number.isInteger(quantity) || quantity <= 0) return null;
  return { productVariantId, quantity };
}

export function buyNowHref(request: BuyNowRequest): string {
  return `/checkout?buyNow=${request.productVariantId}&quantity=${request.quantity}`;
}
