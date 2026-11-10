import { describe, expect, it } from "vitest";
import {
  offerBadges,
  offerConditions,
  offerQuantityHint,
  offerReward,
  visibleOffers,
  type ProductOffer,
} from "./offer-rules";

type Reward = ProductOffer["rewards"][number];
// Ưu đãi từ API luôn có đủ trường (null khi không dùng); test chỉ ghi trường liên quan
const reward = (fields: Partial<Reward> & Pick<Reward, "type">): Reward => ({
  applicationScope: 0,
  value: null,
  maxDiscount: null,
  giftName: null,
  giftQuantity: null,
  giftMode: 0,
  giftRepeatPerMultiple: false,
  ...fields,
});

const gift: ProductOffer = {
  promotionId: 1,
  name: "Mua 10 tặng quà",
  scope: "product",
  logic: 0,
  conditions: [{ type: 2, operator: 1, value: 10 }],
  rewards: [reward({ type: 2, giftName: "Móc khóa", giftQuantity: 1 })],
  endsAt: null,
  variantIds: null,
};

describe("ưu đãi sản phẩm", () => {
  it("chỉ hiện phiên bản khớp, bỏ ưu đãi hết hạn và thời gian hỏng", () => {
    const offers = [
      gift,
      { ...gift, promotionId: 2, variantIds: [7] },
      { ...gift, endsAt: "2026-11-01T00:00:00Z" },
      { ...gift, endsAt: "bad" },
    ];
    const now = Date.parse("2026-11-06T00:00:00Z");
    expect(visibleOffers(offers, 8, now)).toEqual([gift]);
    expect(visibleOffers(offers, 7, now)).toHaveLength(2);
    expect(visibleOffers(offers, null, now)).toEqual([gift]);
    expect(visibleOffers(offers, undefined, now)).toHaveLength(2);
  });
  it("nhắc số lượng còn thiếu và phân biệt > với ≥", () => {
    expect(offerQuantityHint(gift, 9)).toContain("thêm 1");
    expect(offerQuantityHint(gift, 10)).toContain("đã đạt mốc");
    expect(offerQuantityHint({ ...gift, conditions: [{ type: 2, operator: 0, value: 10 }] }, 10)).toContain("thêm 1");
    expect(offerQuantityHint({ ...gift, conditions: [{ type: 2, operator: 1, value: 2.5 }] }, 2)).toContain("thêm 1");
  });
  it("không suy đoán đủ ưu đãi khi còn điều kiện đơn, hạng hoặc AND/OR", () => {
    expect(offerQuantityHint({ ...gift, scope: "order" }, 10)).toBeNull();
    expect(
      offerQuantityHint({ ...gift, conditions: [...gift.conditions!, { type: 1, operator: 1, value: 2 }] }, 10),
    ).toBeNull();
    expect(
      offerQuantityHint(
        { ...gift, logic: 1, conditions: [...gift.conditions!, { type: 0, operator: 1, value: 100000 }] },
        10,
      ),
    ).toBeNull();
    expect(offerQuantityHint({ ...gift, conditions: [{ type: 2, operator: 5, value: 10 }] }, 11)).toBeNull();
  });
  it("diễn giải điều kiện và không coi id hạng là điểm", () => {
    expect(offerConditions(gift)).toBe("Số lượng sản phẩm áp dụng ≥ 10");
    expect(offerConditions({ ...gift, logic: 1, conditions: [...gift.conditions!, { type: 1, operator: 1, value: 891 }] })).toMatch(
      / hoặc Theo điều kiện hạng thành viên/,
    );
    expect(offerConditions({ ...gift, conditions: [{ type: 1, operator: 1, value: 891 }] })).not.toContain("891");
  });
  it("giữ trần giảm / phạm vi từng sản phẩm, quà cùng phiên bản và phân biệt phí ship", () => {
    expect(offerReward(reward({ type: 1, value: 10, maxDiscount: 50000, applicationScope: 1 }))).toMatch(
      /−10% mỗi sản phẩm, tối đa 50.000/,
    );
    expect(offerReward(reward({ type: 2, giftQuantity: 2, giftMode: 2 }))).toBe("Tặng 2 × phiên bản đang mua");
    expect(offerReward(reward({ type: 5, value: 50 }), true)).toBe("Giảm phí ship");
    expect(offerBadges([gift, gift, { ...gift, rewards: [reward({ type: 1, value: 10 })] }])).toEqual(["−10%"]);
    expect(offerBadges([gift])).toEqual([]);
  });
});
