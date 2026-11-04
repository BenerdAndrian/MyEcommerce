import { describe, expect, it } from "vitest";
import { compactMoney, groupByFor, niceScale, periodLabel, rangeFor, statusBreakdown } from "./statistics-rules";

const today = new Date(2026, 10, 5); // 05/11/2026

describe("trang tổng quan", () => {
  it("khoảng ngày của các lựa chọn (gồm cả hôm nay)", () => {
    expect(rangeFor("7d", today)).toEqual({ from: "2026-10-30", to: "2026-11-05" });
    expect(rangeFor("30d", today)).toEqual({ from: "2026-10-07", to: "2026-11-05" });
    expect(rangeFor("month", today)).toEqual({ from: "2026-11-01", to: "2026-11-05" });
    expect(rangeFor("year", today)).toEqual({ from: "2026-01-01", to: "2026-11-05" });
  });

  it("kỳ biểu đồ theo độ dài khoảng", () => {
    expect(groupByFor({ from: "2026-10-07", to: "2026-11-05" })).toBe("day");
    expect(groupByFor({ from: "2026-08-08", to: "2026-11-05" })).toBe("week");
    expect(groupByFor({ from: "2026-01-01", to: "2026-11-05" })).toBe("month");
    expect(periodLabel("2026-10-29", "day")).toBe("29/10");
    expect(periodLabel("2026-10-01", "month")).toBe("Th10/2026");
  });

  it("thang trục y gồm 0 và cả giá trị âm", () => {
    expect(niceScale([680_000, 1_511_500, 300_000])).toEqual({ min: 0, max: 2_000_000, step: 500_000 });
    const withLoss = niceScale([1_000_000, -400_000]);
    expect(withLoss.min).toBeLessThan(0);
    expect(withLoss.max).toBeGreaterThanOrEqual(1_000_000);
    expect(niceScale([])).toEqual({ min: 0, max: 1, step: 1 });
    expect(niceScale([0, 0])).toEqual({ min: 0, max: 1, step: 1 });
  });

  it("tiền rút gọn + nhãn trạng thái đơn tiếng Việt", () => {
    expect(compactMoney(1_500_000)).toBe("1,5 tr");
    expect(compactMoney(-400_000)).toBe("−400 k");
    expect(compactMoney(2_000_000_000)).toBe("2 tỷ");
    expect(statusBreakdown({ Cancelled: 48, Delivered: 73, Mystery: 1 })).toEqual([
      { label: "Đã giao", count: 73 },
      { label: "Đã hủy", count: 48 },
      { label: "Mystery", count: 1 },
    ]);
  });
});
