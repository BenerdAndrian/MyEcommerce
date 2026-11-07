import { describe, expect, it } from "vitest";
import { formatDate, formatDateTime, formatMoney, formatUserName } from "./format";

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

  it("mã tiền tệ trống / sai không làm sập trang", () => {
    expect(normalize(formatMoney(20900, ""))).toBe("20.900 ₫");
    expect(normalize(formatMoney(20900, null))).toBe("20.900 ₫");
    expect(normalize(formatMoney(5, "usd"))).toContain("US$");
    expect(normalize(formatMoney(5, "??"))).toBe("5 ??");
  });
});

describe("formatDate / formatDateTime", () => {
  it("ngày rỗng của C# (0001-01-01) và ngày sai → gạch ngang", () => {
    expect(formatDate("0001-01-01T00:00:00")).toBe("—");
    expect(formatDateTime("0001-01-01T00:00:00Z")).toBe("—");
    expect(formatDate("không phải ngày")).toBe("—");
    expect(formatDate(null)).toBe("—");
  });

  it("ngày thật vẫn hiển thị", () => {
    expect(formatDate("2026-11-03T12:00:00Z")).toContain("2026");
  });
});

describe("formatUserName", () => {
  it("shows the name, falls back to #id, then to a dash", () => {
    expect(formatUserName("thu_ngan", 3)).toBe("thu_ngan");
    expect(formatUserName(null, 3)).toBe("#3");
    expect(formatUserName(undefined, null)).toBe("—");
  });
});
