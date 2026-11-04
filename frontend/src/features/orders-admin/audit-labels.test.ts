import { describe, expect, it } from "vitest";
import { formatMoney } from "@/lib/format";
import { auditFieldLabel, auditValueText } from "./audit-labels";

describe("order audit labels", () => {
  it("translates known fields and keeps unknown ones", () => {
    expect(auditFieldLabel("payment")).toBe("Thanh toán");
    expect(auditFieldLabel("somethingNew")).toBe("somethingNew");
  });

  it("formats money, translates statuses and keeps other values", () => {
    expect(auditValueText("total", "1310900")).toBe(formatMoney(1310900));
    expect(auditValueText("payment", "Paid")).toBe("Đã thanh toán");
    expect(auditValueText("status", "PendingConfirmation")).toBe("Chờ xác nhận");
    expect(auditValueText("returnStatus", "Requested")).toBe("Requested");
    expect(auditValueText("status", null)).toBe("—");
  });
});
