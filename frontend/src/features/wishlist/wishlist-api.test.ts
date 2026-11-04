import { describe, expect, it } from "vitest";
import { isInWishlist, type WishlistItem } from "./wishlist-api";

const item = (productId: number): WishlistItem => ({
  productId,
  productName: `SP ${productId}`,
  primaryImage: null,
  minPrice: 100_000,
  maxPrice: 100_000,
  description: null,
});

describe("isInWishlist", () => {
  it("đúng khi sản phẩm có trong danh sách", () => {
    expect(isInWishlist([item(1), item(2)], 2)).toBe(true);
    expect(isInWishlist([item(1)], 3)).toBe(false);
  });

  it("chưa tải / chưa đăng nhập → false", () => {
    expect(isInWishlist(undefined, 1)).toBe(false);
  });
});
