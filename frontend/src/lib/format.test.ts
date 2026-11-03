import { describe, expect, it } from "vitest";
import { formatMoney } from "./format";

// Intl dùng khoảng trắng không ngắt (U+00A0); chuẩn hóa để so sánh
const normalize = (value: string) => value.replace(/\s/g, " ");

describe("formatMoney", () => {
  it("VND không có phần lẻ, dấu chấm hàng nghìn", () => {
    expect(normalize(formatMoney(1262650))).toBe("1.262.650 ₫");
  });

  it("thiếu giá trị → gạch ngang", () => {
    expect(formatMoney(null)).toBe("—");
    expect(formatMoney(undefined)).toBe("—");
  });
});
