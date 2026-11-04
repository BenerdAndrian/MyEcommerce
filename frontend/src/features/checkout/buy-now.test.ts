import { describe, expect, it } from "vitest";
import { buyNowHref, parseBuyNow } from "./buy-now";

const params = (query: string) => new URLSearchParams(query);

describe("mua ngay", () => {
  it("đọc biến thể + số lượng từ URL, thiếu số lượng = 1", () => {
    expect(parseBuyNow(params("buyNow=16&quantity=3"))).toEqual({ productVariantId: 16, quantity: 3 });
    expect(parseBuyNow(params("buyNow=16"))).toEqual({ productVariantId: 16, quantity: 1 });
  });

  it("sai dạng → null (thanh toán giỏ như thường)", () => {
    expect(parseBuyNow(params(""))).toBeNull();
    expect(parseBuyNow(params("buyNow=abc"))).toBeNull();
    expect(parseBuyNow(params("buyNow=16&quantity=0"))).toBeNull();
    expect(parseBuyNow(params("buyNow=1.5"))).toBeNull();
  });

  it("đường dẫn tạo ra đọc ngược lại được", () => {
    const href = buyNowHref({ productVariantId: 7, quantity: 2 });
    expect(parseBuyNow(new URL(href, "http://localhost").searchParams)).toEqual({ productVariantId: 7, quantity: 2 });
  });
});
