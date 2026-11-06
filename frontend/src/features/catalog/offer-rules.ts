import type { components } from "@/lib/api/schema";
import { formatMoney, formatNumber } from "@/lib/format";

export type ProductOffer = components["schemas"]["OfferDto"];
type Condition = components["schemas"]["OfferConditionDto"];
type Reward = components["schemas"]["OfferRewardDto"];

// Chỉ diễn giải ưu đãi công khai. Không tính giá, số quà hay khả năng cộng dồn thay cho checkout.
export function visibleOffers(offers: ProductOffer[], variantId: number | null | undefined, now: number): ProductOffer[] {
  return offers.filter((offer) => {
    if (offer.endsAt && !(new Date(offer.endsAt).getTime() >= now)) return false;
    return (
      !offer.variantIds?.length ||
      variantId === undefined ||
      (variantId !== null && offer.variantIds.includes(variantId))
    );
  });
}

export function offerCondition(condition: Condition): string {
  if (condition.type === 1) return "Theo điều kiện hạng thành viên (kiểm tra khi thanh toán)";
  const operator = [">", "≥", "=", "≠", "<", "≤"][condition.operator ?? -1];
  if (!operator || condition.value === undefined) return "Điều kiện được kiểm tra khi thanh toán";
  const subject =
    condition.type === 0
      ? "Tổng tiền hàng của đơn"
      : condition.type === 2
        ? "Số lượng sản phẩm áp dụng"
        : "Tiền sản phẩm áp dụng";
  const value = condition.type === 2 ? formatNumber(condition.value) : formatMoney(condition.value);
  return `${subject} ${operator} ${value}`;
}

export function offerConditions(offer: ProductOffer): string {
  const conditions = offer.conditions ?? [];
  return conditions.length
    ? conditions.map(offerCondition).join(offer.logic === 1 ? " hoặc " : " và ")
    : "Tự động áp dụng khi thanh toán";
}

export function offerReward(reward: Reward, compact = false): string {
  const value = reward.value;
  const cap = !compact && (reward.maxDiscount ?? 0) > 0 ? `, tối đa ${formatMoney(reward.maxDiscount)}` : "";
  const scope = !compact && reward.applicationScope === 1 ? " mỗi sản phẩm" : "";
  switch (reward.type) {
    case 0:
      return `−${formatMoney(value)}${scope}${cap}`;
    case 1:
      return `−${formatNumber(value)}%${scope}${cap}`;
    case 2:
      return compact
        ? "Quà tặng"
        : `Tặng ${formatNumber(reward.giftQuantity)} × ${reward.giftMode === 2 ? "phiên bản đang mua" : reward.giftName || "quà tặng"}`;
    case 3:
      return "Miễn phí vận chuyển";
    case 4:
      return compact ? "Giảm phí ship" : `Giảm ${formatMoney(value)} phí vận chuyển${cap}`;
    case 5:
      return compact ? "Giảm phí ship" : `Giảm ${formatNumber(value)}% phí vận chuyển${cap}`;
    default:
      return "Ưu đãi";
  }
}

// Nhãn ưu đãi trên thẻ sản phẩm. Ưu đãi tặng quà không gắn nhãn (user 2026-11-06: hàng bày bán không mang nhãn
// "Quà tặng", dễ hiểu nhầm là hàng tặng); quà vẫn được giải thích ở trang sản phẩm và tính ở checkout.
export function offerBadges(offers: ProductOffer[]): string[] {
  return [
    ...new Set(
      offers.flatMap((offer) =>
        (offer.rewards ?? []).filter((reward) => reward.type !== 2).map((reward) => offerReward(reward, true)),
      ),
    ),
  ].slice(0, 2);
}

// Chỉ nhắc mốc số lượng khi có đúng một điều kiện về số lượng. Với AND/OR nhiều điều kiện,
// hạng thành viên, tổng đơn hoặc mốc trên/dưới khác, hiện điều kiện gốc thay vì suy đoán đủ ưu đãi.
export function offerQuantityHint(offer: ProductOffer, quantity: number): string | null {
  const conditions = offer.conditions ?? [];
  if (offer.scope !== "product" || conditions.length !== 1 || !Number.isInteger(quantity) || quantity < 1) return null;
  const rule = conditions[0];
  if (
    rule.type !== 2 ||
    rule.value === undefined ||
    !Number.isFinite(rule.value) ||
    (rule.operator !== 0 && rule.operator !== 1)
  )
    return null;
  const threshold = rule.operator === 0 ? Math.floor(rule.value) + 1 : Math.ceil(rule.value);
  const missing = threshold - quantity;
  return missing > 0
    ? `Chọn thêm ${formatNumber(missing)} sản phẩm áp dụng để đạt mốc ưu đãi.`
    : "Số lượng đang chọn đã đạt mốc ưu đãi.";
}
