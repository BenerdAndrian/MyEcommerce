import { describe, expect, it } from "vitest";
import { claimSummary, codeDates, codeFormErrors, toTimeSpanDays, type CodeForm } from "./code-rules";
import {
  emptyReward,
  fromPromotionDetail,
  promotionState,
  toPromotionPayload,
  validatePromotionForm,
  type PromotionDetail,
  type PromotionFormValues,
} from "./promotion-rules";

const base: PromotionFormValues = {
  code: "SALE10",
  name: "Giảm 10%",
  description: "",
  userApplied: false,
  isActive: true,
  priority: "1",
  stackable: false,
  channels: 3,
  usageLimit: "",
  logicalOperator: 0,
  startedAt: "2026-11-01T00:00",
  endedAt: "2026-11-30T23:59",
  noEnd: false,
  rules: [{ type: 0, operator: 1, value: "500000" }],
  rewards: [{ ...emptyReward(), type: 1, value: "10", maxDiscount: "50000" }],
  targets: [{ kind: "category", id: 3, productId: null, label: "Áo" }],
};

describe("promotionState", () => {
  const now = new Date("2026-11-10T00:00:00Z");
  it("tắt > chưa tới > hết hạn > đang chạy", () => {
    expect(promotionState({ isActive: false, startedAt: "2026-11-01T00:00:00Z", endedAt: null }, now)).toBe("off");
    expect(promotionState({ isActive: true, startedAt: "2026-12-01T00:00:00Z", endedAt: null }, now)).toBe("scheduled");
    expect(
      promotionState({ isActive: true, startedAt: "2026-10-01T00:00:00Z", endedAt: "2026-11-01T00:00:00Z" }, now),
    ).toBe("ended");
    expect(promotionState({ isActive: true, startedAt: "2026-10-01T00:00:00Z", endedAt: null }, now)).toBe("running");
  });
});

describe("validatePromotionForm", () => {
  it("quà bất kỳ cần sản phẩm; quà cùng phiên bản cần đối tượng và không cần chọn quà", () => {
    const gift = { ...emptyReward(), type: 2, giftMode: 1 as const };
    expect(validatePromotionForm({ ...base, rewards: [gift] }).join(" ")).toMatch(/chọn sản phẩm quà/);
    expect(validatePromotionForm({ ...base, rewards: [{ ...gift, productId: 2 }] })).toEqual([]);
    expect(validatePromotionForm({ ...base, rewards: [{ ...gift, giftMode: 2 }] })).toEqual([]);
    expect(validatePromotionForm({ ...base, targets: [], rewards: [{ ...gift, giftMode: 2 }] }).join(" ")).toMatch(
      /cần chọn sản phẩm/,
    );
  });
  it("form hợp lệ không có lỗi", () => {
    expect(validatePromotionForm(base)).toEqual([]);
  });
  it("bắt lỗi thời gian, phần trăm, quà thiếu phiên bản, đối tượng chưa chọn", () => {
    const errors = validatePromotionForm({
      ...base,
      endedAt: "2026-10-01T00:00",
      rewards: [
        { ...emptyReward(), type: 1, value: "150" },
        { ...emptyReward(), type: 2, quantity: "0" },
      ],
      targets: [{ kind: "tag", id: null, productId: null, label: "" }],
    });
    expect(errors.join(" ")).toMatch(/kết thúc phải sau/);
    expect(errors.join(" ")).toMatch(/Phần thưởng 1: phần trăm/);
    expect(errors.join(" ")).toMatch(/Phần thưởng 2: chọn phiên bản/);
    expect(errors.join(" ")).toMatch(/Phần thưởng 2: số lượng/);
    expect(errors.join(" ")).toMatch(/Đối tượng 1/);
  });
  it("không giới hạn thời gian thì không cần ngày kết thúc", () => {
    expect(validatePromotionForm({ ...base, noEnd: true, endedAt: "" })).toEqual([]);
  });
});

describe("toPromotionPayload", () => {
  it("đổi kiểu quà xóa các id cũ, giữ cờ lặp chỉ cho quà", () => {
    const gift = { ...emptyReward(), type: 2, productId: 2, variantId: 7, repeat: true };
    const rewards = toPromotionPayload({
      ...base,
      rewards: [gift, { ...gift, giftMode: 1 }, { ...gift, giftMode: 2 }, { ...gift, type: 1, value: "10" }],
    }).promotionRewards;
    expect(rewards[0]).toMatchObject({ productId: 2, productVariantId: 7, giftMode: 0, giftRepeatPerMultiple: true });
    expect(rewards[1]).toMatchObject({
      productId: 2,
      productVariantId: null,
      giftMode: 1,
      giftRepeatPerMultiple: true,
    });
    expect(rewards[2]).toMatchObject({
      productId: null,
      productVariantId: null,
      giftMode: 2,
      giftRepeatPerMultiple: true,
    });
    expect(rewards[3]).toMatchObject({
      productId: null,
      productVariantId: null,
      quantity: null,
      giftMode: 0,
      giftRepeatPerMultiple: false,
    });
  });
  it("chỉ gửi trường đúng loại thưởng / đối tượng", () => {
    const body = toPromotionPayload({
      ...base,
      rewards: [
        { ...emptyReward(), type: 1, value: "10", maxDiscount: "50000", variantId: 9 },
        { ...emptyReward(), type: 2, variantId: 7, productId: 2, quantity: "2", value: "99" },
      ],
      targets: [
        { kind: "variant", id: 7, productId: 2, label: "x" },
        { kind: "tag", id: 4, productId: null, label: "y" },
      ],
    });
    expect(body.promotionRewards[0]).toMatchObject({ value: 10, maxDiscountAmount: 50000, productVariantId: null });
    expect(body.promotionRewards[1]).toMatchObject({ value: null, productVariantId: 7, productId: 2, quantity: 2 });
    expect(body.promotionTargets).toEqual([
      { categoryId: null, tagId: null, productId: null, productVariantId: 7 },
      { categoryId: null, tagId: 4, productId: null, productVariantId: null },
    ]);
    expect(body.usageLimit).toBeNull();
    expect(body.logicalOperator).toBeNull(); // 1 điều kiện
    expect(
      toPromotionPayload({ ...base, logicalOperator: 1, rules: [...base.rules, { type: 2, operator: 1, value: "2" }] })
        .logicalOperator,
    ).toBe(1);
    expect(body.endedAt).not.toBeNull();
    expect(toPromotionPayload({ ...base, noEnd: true }).endedAt).toBeNull();
  });
});

describe("fromPromotionDetail", () => {
  it("chi tiết backend → form giữ phạm vi thưởng + loại đối tượng", () => {
    const detail: PromotionDetail = {
      promotionId: 1,
      promotionCode: "A",
      promotionName: "B",
      description: null,
      usageLimit: 50,
      logicalOperator: 1,
      priority: 3,
      isStackable: true,
      channels: 1,
      isActive: true,
      voucherCount: 0,
      voucherUsedCount: 0,
      couponCount: 0,
      couponUsedCount: 0,
      unlimitedTimeDays: false,
      isUserAppliedPromotion: true,
      needsActiveCode: false,
      startedAt: "2026-11-01T00:00:00Z",
      endedAt: null,
      promotionTargets: [
        {
          promotionTargetId: 1,
          targetType: 3,
          productVariantId: null,
          productId: null,
          productName: null,
          categoryId: 5,
          categoryName: "Giày",
          tagId: null,
          tagName: null,
        },
      ],
      promotionRules: [{ promotionRuleId: 1, promotionRuleType: 2, promotionOperator: 1, value: "2" }],
      promotionRewards: [
        {
          promotionRewardId: 1,
          promotionRewardTypes: 0,
          rewardApplicationScope: 1,
          value: 1000,
          maxDiscountAmount: null,
          productVariantId: null,
          productId: null,
          productName: null,
          productQuantity: null,
        },
      ],
    };
    const form = fromPromotionDetail(detail);
    expect(form.noEnd).toBe(true);
    expect(form.usageLimit).toBe("50");
    expect(form.rewards[0].scope).toBe(1);
    expect(form.targets[0]).toMatchObject({ kind: "category", id: 5, label: "Giày" });
    expect(form.rules[0]).toEqual({ type: 2, operator: 1, value: "2" });
    const gifts = fromPromotionDetail({
      ...detail,
      promotionRewards: [
        {
          ...detail.promotionRewards[0],
          promotionRewardTypes: 2,
          productQuantity: 3,
          giftMode: 2,
          giftRepeatPerMultiple: true,
        },
      ],
    });
    expect(gifts.rewards[0]).toMatchObject({ quantity: "3", giftMode: 2, repeat: true });
    expect(toPromotionPayload(gifts).promotionRewards[0]).toMatchObject({
      quantity: 3,
      giftMode: 2,
      giftRepeatPerMultiple: true,
    });
  });
});

describe("voucher / coupon", () => {
  const form: CodeForm = {
    name: "V",
    code: "C",
    description: "",
    startedAt: "2026-11-02T00:00",
    endedAt: "",
    usageLimit: "",
    validDays: "",
    claimable: false,
    claimLimit: "",
  };
  it("voucher khách tự lưu: số lượt lưu ≥ 1 hoặc trống; tóm tắt cho màn quản trị", () => {
    const ok = { ...form, endedAt: "2026-11-20T00:00" };
    expect(codeFormErrors("voucher", { ...ok, claimable: true, claimLimit: "1000" }, "2026-11-30T23:59")).toEqual([]);
    expect(codeFormErrors("voucher", { ...ok, claimable: true, claimLimit: "" }, "2026-11-30T23:59")).toEqual([]);
    expect(
      codeFormErrors("voucher", { ...ok, claimable: true, claimLimit: "0" }, "2026-11-30T23:59").join(" "),
    ).toMatch(/Số lượt lưu/);
    // Tắt tự lưu thì bỏ qua ô số lượt
    expect(codeFormErrors("voucher", { ...ok, claimable: false, claimLimit: "abc" }, "2026-11-30T23:59")).toEqual([]);
    expect(claimSummary({ isClaimable: true, claimLimit: 1000, claimedCount: 12 })).toBe("Khách tự lưu 12/1000");
    expect(claimSummary({ isClaimable: true, claimLimit: 0, claimedCount: 3 })).toMatch(/không giới hạn/);
    expect(claimSummary({ isClaimable: false, claimLimit: 0, claimedCount: 0 })).toBe("Chỉ cấp tay");
  });
  it("khuyến mãi có hạn → mã cần ngày kết thúc không vượt khuyến mãi", () => {
    expect(codeFormErrors("coupon", form, "2026-11-30T23:59").join(" ")).toMatch(/cần ngày kết thúc/);
    expect(codeFormErrors("coupon", { ...form, endedAt: "2026-12-05T00:00" }, "2026-11-30T23:59").join(" ")).toMatch(
      /không được kết thúc sau/,
    );
    expect(codeFormErrors("voucher", { ...form, endedAt: "2026-11-20T00:00" }, "2026-11-30T23:59")).toEqual([]);
  });
  it("khuyến mãi không hạn → voucher cần số ngày hiệu lực; gửi TimeSpan, không gửi ngày kết thúc", () => {
    expect(codeFormErrors("voucher", form, null).join(" ")).toMatch(/số ngày hiệu lực/);
    const dates = codeDates("voucher", { ...form, validDays: "7", endedAt: "2026-11-20T00:00" }, null);
    expect(dates.endedAt).toBeNull();
    expect(dates.validTimeDays).toBe("7.00:00:00");
    expect(codeFormErrors("coupon", form, null)).toEqual([]);
    expect(toTimeSpanDays("")).toBeNull();
  });
});
