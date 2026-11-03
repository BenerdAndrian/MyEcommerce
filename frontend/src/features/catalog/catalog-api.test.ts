import { describe, expect, it } from "vitest";
import { productSearchParams } from "./catalog-api";

describe("productSearchParams", () => {
  it("mặc định: chỉ sản phẩm đang bán, mới nhất, trang 1, 12 sản phẩm", () => {
    expect(Object.fromEntries(productSearchParams({}))).toEqual({
      IsActive: "true",
      SortBy: "newest",
      CurrentPage: "1",
      PageSize: "12",
    });
  });

  it("đổi bộ lọc sang tham số của backend", () => {
    const params = productSearchParams({
      categoryId: 3,
      search: "  tai nghe ",
      sort: "priceDesc",
      inStock: true,
      page: 2,
    });
    expect(Object.fromEntries(params)).toMatchObject({
      CategoryId: "3",
      Search: "tai nghe",
      SortBy: "price",
      Descending: "true",
      InStock: "true",
      CurrentPage: "2",
    });
  });

  it("giới hạn trang và cỡ trang", () => {
    const params = productSearchParams({ page: -4, pageSize: 500 });
    expect([params.get("CurrentPage"), params.get("PageSize")]).toEqual(["1", "48"]);
  });
});
