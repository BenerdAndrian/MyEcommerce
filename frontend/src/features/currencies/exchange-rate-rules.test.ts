import { describe, expect, it } from "vitest";
import { parseDecimal, parseRateForm } from "./exchange-rate-rules";

const form = { from: "usd", to: "vnd", rate: "25.350,5", source: " Vietcombank ", effectiveAt: "", note: "" };

describe("tỷ giá", () => {
  it("đọc số kiểu Việt Nam và kiểu quốc tế", () => {
    expect(parseDecimal("25.350,5")).toBe(25350.5);
    expect(parseDecimal("25350.5")).toBe(25350.5);
    expect(parseDecimal("0,0000394")).toBe(0.0000394);
    expect(parseDecimal("abc")).toBeNull();
    expect(parseDecimal("")).toBeNull();
  });

  it("chuẩn hóa form thành body API", () => {
    expect(parseRateForm(form)).toEqual({
      fromCurrency: "USD",
      toCurrency: "VND",
      rate: 25350.5,
      source: "Vietcombank",
      effectiveAt: undefined,
      note: undefined,
    });
  });

  it("từ chối mã tiền sai, cặp trùng, tỷ giá ≤ 0, thiếu nguồn", () => {
    expect(parseRateForm({ ...form, from: "US" })).toHaveProperty("error");
    expect(parseRateForm({ ...form, to: "usd" })).toEqual({ error: "Hai tiền tệ phải khác nhau." });
    expect(parseRateForm({ ...form, rate: "0" })).toHaveProperty("error");
    expect(parseRateForm({ ...form, source: " " })).toEqual({ error: "Ghi rõ nguồn tỷ giá." });
  });
});
