import { describe, expect, it } from "vitest";
import { buyerSchema } from "./invoice-buyer-form";

const base = { buyerType: 0 as const, name: "", taxCode: "", address: "", email: "" };

describe("buyerSchema (khớp InvoiceBuyerRules của backend)", () => {
  it("cá nhân: không khai gì vẫn hợp lệ; MST cá nhân 10 hoặc 12 số", () => {
    expect(buyerSchema.safeParse(base).success).toBe(true);
    expect(buyerSchema.safeParse({ ...base, taxCode: "001234567890" }).success).toBe(true);
    expect(buyerSchema.safeParse({ ...base, taxCode: "12345" }).success).toBe(false);
  });

  it("công ty: cần tên, MST 10 số (chi nhánh 10-3) và địa chỉ", () => {
    const company = { ...base, buyerType: 1 as const, name: "Cty A", taxCode: "0100000000", address: "HN" };
    expect(buyerSchema.safeParse(company).success).toBe(true);
    expect(buyerSchema.safeParse({ ...company, taxCode: "0100000000-001" }).success).toBe(true);
    const missing = buyerSchema.safeParse({ ...base, buyerType: 1 as const });
    expect(missing.error?.issues.map((i) => i.path[0]).sort()).toEqual(["address", "name", "taxCode"]);
  });

  it("email sai định dạng bị từ chối", () => {
    expect(buyerSchema.safeParse({ ...base, email: "abc" }).success).toBe(false);
  });
});
