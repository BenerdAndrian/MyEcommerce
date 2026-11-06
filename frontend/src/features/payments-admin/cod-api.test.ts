import { describe, expect, it } from "vitest";
import { codConfirmBlocker } from "./cod-api";

describe("codConfirmBlocker", () => {
  const ok = { amount: "150000", reference: "GHN-PHIEN-77", reason: "Đối chiếu sao kê ngân hàng" };
  it("gửi được khi đủ số tiền, mã chứng từ, lý do", () => {
    expect(codConfirmBlocker(ok)).toBeNull();
  });
  it("chặn số tiền ≤ 0, mã quá ngắn, lý do quá ngắn", () => {
    expect(codConfirmBlocker({ ...ok, amount: "0" })).toMatch(/số tiền/);
    expect(codConfirmBlocker({ ...ok, amount: "abc" })).toMatch(/số tiền/);
    expect(codConfirmBlocker({ ...ok, reference: " x " })).toMatch(/chứng từ/);
    expect(codConfirmBlocker({ ...ok, reason: "ngắn" })).toMatch(/lý do/);
  });
});
