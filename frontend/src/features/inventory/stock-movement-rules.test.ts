import { describe, expect, it } from "vitest";
import { formatDelta, movementEffect, stockTitle } from "./stock-movement-rules";

describe("movementEffect", () => {
  it("nhập / xuất đổi tồn trong kho, giữ / trả giữ đổi phần giữ, điều chỉnh giữ dấu", () => {
    expect(movementEffect(0, 5)).toEqual({ field: "onHand", delta: 5 });
    expect(movementEffect(4, 2)).toEqual({ field: "onHand", delta: -2 });
    expect(movementEffect(6, 3)).toEqual({ field: "onHand", delta: -3 });
    expect(movementEffect(2, 1)).toEqual({ field: "reserved", delta: 1 });
    expect(movementEffect(3, 1)).toEqual({ field: "reserved", delta: -1 });
    expect(movementEffect(1, -2)).toEqual({ field: "onHand", delta: -2 });
  });
});

describe("formatDelta / stockTitle", () => {
  it("ghi dấu cộng cho số dương; tên kèm phiên bản khi có", () => {
    expect(formatDelta(3)).toBe("+3");
    expect(formatDelta(-2)).toBe("-2");
    expect(stockTitle({ productName: "Mì SiuKay", variantLabel: "Hải sản · Cấp 1" })).toBe(
      "Mì SiuKay — Hải sản · Cấp 1",
    );
    expect(stockTitle({ productName: "Áo", variantLabel: null })).toBe("Áo");
  });
});
