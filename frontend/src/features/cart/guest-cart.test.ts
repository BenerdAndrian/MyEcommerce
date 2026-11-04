import { describe, expect, it } from "vitest";
import { addGuestItem, setGuestQuantity, type GuestCartItem } from "./guest-cart";

const item = (productVariantId: number, quantity = 1): GuestCartItem => ({
  productVariantId,
  productId: 1,
  productName: "SP",
  imageUrl: null,
  price: 100_000,
  quantity,
  options: [],
});

describe("giỏ của khách chưa đăng nhập", () => {
  it("thêm cùng biến thể → cộng dồn số lượng, biến thể khác → thêm dòng", () => {
    const once = addGuestItem([], item(1, 2));
    expect(addGuestItem(once, item(1, 3))).toEqual([item(1, 5)]);
    expect(addGuestItem(once, item(2))).toHaveLength(2);
  });

  it("đổi số lượng; số lượng 0 → bỏ dòng", () => {
    expect(setGuestQuantity([item(1), item(2)], 2, 4)).toEqual([item(1), item(2, 4)]);
    expect(setGuestQuantity([item(1), item(2)], 1, 0)).toEqual([item(2)]);
  });
});
