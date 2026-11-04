import { describe, expect, it } from "vitest";
import { clampPoints } from "./checkout-extras";

describe("clampPoints", () => {
  it("giữ trong [tối thiểu, tối đa], làm tròn xuống, rỗng / âm = 0", () => {
    expect(clampPoints(150.7, 100, 500)).toBe(150);
    expect(clampPoints(50, 100, 500)).toBe(100);
    expect(clampPoints(900, 100, 500)).toBe(500);
    expect(clampPoints(Number(""), 100, 500)).toBe(0);
    expect(clampPoints(-5, 100, 500)).toBe(0);
  });

  it("tối thiểu lớn hơn tối đa (đơn quá nhỏ) → 0", () => {
    expect(clampPoints(50, 100, 80)).toBe(0);
  });
});
