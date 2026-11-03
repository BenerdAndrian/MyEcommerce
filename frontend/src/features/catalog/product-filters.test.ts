import { describe, expect, it } from "vitest";
import { parseProductQuery, productsHref } from "./product-filters";

describe("parseProductQuery", () => {
  it("đọc bộ lọc từ URL, bỏ giá trị sai", () => {
    expect(
      parseProductQuery({ category: "3", search: " tai nghe ", sort: "priceAsc", inStock: "1", page: "2" }),
    ).toEqual({ categoryId: 3, search: "tai nghe", sort: "priceAsc", inStock: true, page: 2, pageSize: 12 });
    expect(parseProductQuery({ category: "abc", sort: "hack", page: "-1" })).toEqual({
      categoryId: undefined,
      search: undefined,
      sort: "newest",
      inStock: false,
      page: 1,
      pageSize: 12,
    });
  });
});

describe("productsHref", () => {
  const query = parseProductQuery({ category: "3", sort: "priceAsc", page: "4" });

  it("đổi bộ lọc → về trang 1, giữ bộ lọc khác", () => {
    expect(productsHref(query, { inStock: true })).toBe("/products?category=3&sort=priceAsc&inStock=1");
  });

  it("đổi trang → giữ nguyên bộ lọc", () => {
    expect(productsHref(query, { page: 5 })).toBe("/products?category=3&sort=priceAsc&page=5");
  });

  it("bỏ tham số mặc định cho URL gọn", () => {
    expect(productsHref(parseProductQuery({}))).toBe("/products");
    expect(productsHref(query, { categoryId: undefined, sort: "newest" })).toBe("/products");
  });
});
