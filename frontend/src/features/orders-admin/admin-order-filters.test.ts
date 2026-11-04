import { describe, expect, it } from "vitest";
import { adminOrdersHref, parseAdminOrderQuery } from "./admin-order-filters";

describe("admin order filters", () => {
  it("keeps valid enum values and dates, drops the rest", () => {
    expect(
      parseAdminOrderQuery(new URLSearchParams("q=0901&status=0&payment=99&from=2026-11-01&to=bad&page=2")),
    ).toEqual({
      search: "0901",
      status: 0,
      paymentStatus: undefined,
      from: "2026-11-01",
      to: undefined,
      page: 2,
    });
  });

  it("writes status 0 (pending) to the URL and resets the page on filter change", () => {
    expect(adminOrdersHref({ page: 3 }, { status: 0 })).toBe("/admin/orders?status=0");
    expect(adminOrdersHref({ status: 0, page: 1 }, { page: 2 })).toBe("/admin/orders?status=0&page=2");
    expect(adminOrdersHref({ status: 0, page: 1 }, { status: undefined })).toBe("/admin/orders");
  });
});
