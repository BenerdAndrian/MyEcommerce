import { describe, expect, it } from "vitest";
import { InvoiceAdjustmentKind } from "./invoice-api";
import { adjustmentLabel, totalAfterAdjustments } from "./invoice-rules";

const adjustment = (kind: 0 | 1, totalAmount: number) => ({
  kind,
  invoiceNo: "0000009",
  series: "1C26TFK",
  lookupCode: null,
  issuedAt: null,
  totalAmount,
});

describe("invoice adjustments for customers", () => {
  it("labels adjustment and replacement invoices", () => {
    expect(adjustmentLabel(InvoiceAdjustmentKind.Adjustment)).toBe("Hóa đơn điều chỉnh giảm");
    expect(adjustmentLabel(InvoiceAdjustmentKind.Replacement)).toBe("Hóa đơn thay thế");
  });

  it("subtracts refund adjustments from the original or the latest replacement", () => {
    expect(totalAfterAdjustments({ totalAmount: 1_192_810, adjustments: [] })).toBeNull();
    expect(totalAfterAdjustments({ totalAmount: 1_192_810 })).toBeNull();
    expect(totalAfterAdjustments({ totalAmount: 1_192_810, adjustments: [adjustment(0, -1_134_295)] })).toBe(58_515);
    expect(
      totalAfterAdjustments({ totalAmount: 500, adjustments: [adjustment(1, 450), adjustment(0, -100)] }),
    ).toBe(350);
  });
});
