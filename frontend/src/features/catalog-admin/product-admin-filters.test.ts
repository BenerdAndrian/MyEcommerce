import { describe, expect, it } from "vitest";
import { adminProductsHref, parseAdminProductQuery } from "./product-admin-filters";

describe("admin product filters", () => {
  it("parses valid values and drops the rest", () => {
    expect(parseAdminProductQuery(new URLSearchParams("q=ao&category=3&brand=x&status=nope&page=0"))).toEqual({
      search: "ao",
      categoryId: 3,
      brandId: undefined,
      status: "all",
      page: 1,
    });
  });

  it("resets the page when a filter changes and keeps defaults off the URL", () => {
    const query = { search: "ao", categoryId: 3, status: "inactive" as const, page: 2 };
    expect(adminProductsHref(query, { categoryId: undefined })).toBe("/admin/products?q=ao&status=inactive");
    expect(adminProductsHref(query, { page: 3 })).toBe("/admin/products?q=ao&category=3&status=inactive&page=3");
  });
});
