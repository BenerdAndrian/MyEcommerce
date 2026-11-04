import { describe, expect, it } from "vitest";
import { toggleGuestWishlist } from "./guest-wishlist";
import type { WishlistItem } from "./wishlist-api";

const item = (productId: number): WishlistItem => ({
  productId,
  productName: "SP",
  primaryImage: null,
  minPrice: 1,
  maxPrice: 1,
  description: null,
});

describe("toggleGuestWishlist", () => {
  it("chưa có → thêm; đã có → bỏ", () => {
    const added = toggleGuestWishlist([item(1)], item(2));
    expect(added.map((x) => x.productId)).toEqual([1, 2]);
    expect(toggleGuestWishlist(added, item(1)).map((x) => x.productId)).toEqual([2]);
  });
});
