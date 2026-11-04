import { describe, expect, it } from "vitest";
import { commentFormData, ratingSummary } from "./reviews-api";

describe("ratingSummary", () => {
  it("trung bình 1 chữ số thập phân + số lượt từng mức", () => {
    const s = ratingSummary([{ score: 5 }, { score: 4 }, { score: 4 }]);
    expect(s.average).toBe(4.3);
    expect(s.total).toBe(3);
    expect(s.counts.find((c) => c.star === 4)?.count).toBe(2);
  });

  it("chưa có đánh giá → 0", () => {
    expect(ratingSummary([]).average).toBe(0);
  });
});

describe("commentFormData", () => {
  it("Content đã cắt khoảng trắng + từng ảnh dưới tên Images", () => {
    const form = commentFormData("  tốt  ", [new File(["a"], "a.jpg"), new File(["b"], "b.jpg")]);
    expect(form.get("Content")).toBe("tốt");
    expect(form.getAll("Images")).toHaveLength(2);
  });
});
