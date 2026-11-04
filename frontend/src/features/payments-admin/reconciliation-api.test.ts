import { describe, expect, it } from "vitest";
import { outcomeText } from "./reconciliation-api";

describe("outcomeText", () => {
  it("đã trả / chưa trả là kết luận; còn lại giữ nguyên", () => {
    expect(outcomeText("Paid", "00").tone).toBe("success");
    expect(outcomeText("NotPaid", "02").text).toContain("chưa thanh toán");
    expect(outcomeText("Unknown", "timeout").tone).toBe("warning");
  });
});
