import { describe, expect, it } from "vitest";
import { voucherDeadline } from "@/features/vouchers/voucher-wallet";
import { rankProgress } from "./loyalty-view";

describe("rankProgress", () => {
  it("phần trăm điểm hiện có trên mốc hạng kế tiếp", () => {
    expect(rankProgress(250, 750)).toBe(25);
    expect(rankProgress(0, 0)).toBe(0);
    expect(rankProgress(10, null)).toBe(100);
  });
});

describe("voucherDeadline", () => {
  it("lấy hạn sớm hơn giữa hạn riêng của khách và hạn voucher", () => {
    expect(voucherDeadline({ expiredAt: "2026-12-01T00:00:00Z", endedAt: "2026-11-20T00:00:00Z" })).toBe("2026-11-20T00:00:00Z");
    expect(voucherDeadline({ expiredAt: null, endedAt: null })).toBeNull();
  });
});
