import { describe, expect, it } from "vitest";
import { claimableNote } from "./claimable-vouchers";

describe("claimableNote", () => {
  it("còn lượt + hạn theo ngày kết thúc", () => {
    expect(claimableNote({ remaining: 998, endedAt: "2026-11-30T10:00:00Z", validTimeDays: null })).toMatch(/^Còn 998 lượt · HSD /);
  });
  it("không giới hạn lượt, hạn tính từ lúc lưu", () => {
    expect(claimableNote({ remaining: null, endedAt: null, validTimeDays: "7.00:00:00" })).toBe("Dùng trong 7 ngày sau khi lưu");
  });
});
