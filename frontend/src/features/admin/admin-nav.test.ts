import { describe, expect, it } from "vitest";
import { ADMIN_NAV, activeNavHref, visibleNav } from "./admin-nav";

describe("menu quản trị", () => {
  it("mục đang mở là mục khớp dài nhất; /admin chỉ khớp trang tổng quan", () => {
    expect(activeNavHref("/admin/invoices/issuer", ADMIN_NAV)).toBe("/admin/invoices/issuer");
    expect(activeNavHref("/admin/invoices/7071", ADMIN_NAV)).toBe("/admin/invoices");
    expect(activeNavHref("/admin/report-reasons", ADMIN_NAV)).toBe("/admin/report-reasons");
    expect(activeNavHref("/admin", ADMIN_NAV)).toBe("/admin");
    expect(activeNavHref("/admin/unknown", ADMIN_NAV)).toBeNull();
  });

  it("nhân viên kho thấy đúng các mục của vai trò", () => {
    expect(visibleNav(["Warehouse"]).map((item) => item.href)).toEqual([
      "/admin",
      "/admin/after-sales",
      "/admin/fulfillment",
      "/admin/inventory",
      "/admin/transfers",
      "/admin/stocktakes",
      "/admin/low-stock",
      "/admin/replenishment",
      "/admin/chat",
    ]);
  });
});
