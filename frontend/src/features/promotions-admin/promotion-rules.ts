import type { StatusMap } from "@/components/common/data-display";

// Khuyến mãi phía quản trị: nhãn enum backend, trạng thái theo thời gian, form ↔ payload CreatePromotionDto.
// Backend (PromotionService) kiểm lại mọi điều kiện; ở đây chỉ dựng form đúng hình và báo lỗi sớm.

// PromotionRuleType
export const RULE_TYPES = [
  { value: 0, label: "Tổng tiền hàng của đơn", unit: "₫" },
  // Giá trị = id hạng (backend so theo điểm của hạng đó) → màn hình cho chọn hạng, không gõ số
  { value: 1, label: "Hạng thành viên", unit: "" },
  { value: 2, label: "Số lượng sản phẩm áp dụng", unit: "sp" },
  { value: 3, label: "Tiền của sản phẩm áp dụng", unit: "₫" },
] as const;

export const RANK_RULE = 1;

// PromotionOperator
export const OPERATORS = [
  { value: 0, label: ">" },
  { value: 1, label: "≥" },
  { value: 2, label: "=" },
  { value: 3, label: "≠" },
  { value: 4, label: "<" },
  { value: 5, label: "≤" },
] as const;

// PromotionRewardTypes
export const REWARD_TYPES = [
  { value: 0, label: "Giảm số tiền", needs: "amount" },
  { value: 1, label: "Giảm theo %", needs: "percent" },
  { value: 2, label: "Tặng quà", needs: "gift" },
  { value: 3, label: "Miễn phí vận chuyển", needs: "none" },
  { value: 4, label: "Giảm tiền phí vận chuyển", needs: "amount" },
  { value: 5, label: "Giảm % phí vận chuyển", needs: "percent" },
] as const;
export type RewardNeeds = (typeof REWARD_TYPES)[number]["needs"];
export function rewardNeeds(type: number): RewardNeeds {
  return REWARD_TYPES.find((item) => item.value === type)?.needs ?? "none";
}

// RewardApplicationScope
export const REWARD_SCOPES = [
  { value: 0, label: "Trên tổng" },
  { value: 1, label: "Trên từng sản phẩm" },
] as const;

// PromotionTargetType (theo trường id được điền)
export const TARGET_TYPES = [
  { value: "category", label: "Danh mục" },
  { value: "tag", label: "Tag" },
  { value: "product", label: "Sản phẩm (mọi phiên bản)" },
  { value: "variant", label: "Một phiên bản" },
] as const;
export type TargetKind = (typeof TARGET_TYPES)[number]["value"];

// PromotionChannels (cờ bit)
export const CHANNELS = [
  { value: 3, label: "Online + cửa hàng" },
  { value: 1, label: "Chỉ online" },
  { value: 2, label: "Chỉ tại cửa hàng" },
] as const;
export function channelLabel(value: number): string {
  return CHANNELS.find((item) => item.value === value)?.label ?? "—";
}

// Trạng thái hiển thị: tắt tay > chưa tới giờ > đã hết hạn > đang chạy
export type PromotionState = "off" | "scheduled" | "ended" | "running";
export const PROMOTION_STATE: StatusMap<PromotionState> = {
  running: { label: "Đang chạy", tone: "success" },
  scheduled: { label: "Sắp diễn ra", tone: "info" },
  ended: { label: "Đã kết thúc", tone: "neutral" },
  off: { label: "Đã tắt", tone: "warning" },
};
export function promotionState(
  item: { isActive: boolean; startedAt: string; endedAt: string | null },
  now: Date = new Date(),
): PromotionState {
  if (!item.isActive) return "off";
  if (new Date(item.startedAt) > now) return "scheduled";
  if (item.endedAt && new Date(item.endedAt) < now) return "ended";
  return "running";
}

// ---------- Form ----------
export type RuleRow = { type: number; operator: number; value: string };
export type RewardRow = {
  type: number;
  scope: number;
  value: string;
  maxDiscount: string;
  productId: number | null;
  variantId: number | null;
  quantity: string;
  // Quà: kiểu (GIFT_MODES) + lặp theo bội số; giftLabel chỉ để hiển thị quà đã chọn
  giftMode: GiftModeValue;
  repeat: boolean;
  giftLabel: string;
};
export type TargetRow = { kind: TargetKind; id: number | null; productId: number | null; label: string };

export type PromotionFormValues = {
  code: string;
  name: string;
  description: string;
  userApplied: boolean;
  isActive: boolean;
  priority: string;
  stackable: boolean;
  channels: number;
  usageLimit: string;
  logicalOperator: number;
  startedAt: string; // datetime-local (giờ trình duyệt)
  endedAt: string;
  noEnd: boolean;
  rules: RuleRow[];
  rewards: RewardRow[];
  targets: TargetRow[];
};

export const emptyReward = (): RewardRow => ({
  type: 0,
  scope: 0,
  value: "",
  maxDiscount: "",
  productId: null,
  variantId: null,
  quantity: "1",
  giftMode: 0,
  repeat: false,
  giftLabel: "",
});

// GiftMode của backend: quà là phiên bản nào (user 2026-11-05)
export const GIFT_MODES = [
  { value: 0, label: "Một phiên bản cố định", hint: "Chọn đúng phiên bản làm quà." },
  { value: 1, label: "Sản phẩm, phiên bản nào cũng được", hint: "Hệ thống tặng phiên bản còn hàng." },
  {
    value: 2,
    label: "Cùng phiên bản khách mua",
    hint: "Mua vị nào tặng vị đó; hết hàng thì tặng phiên bản khác của cùng sản phẩm, không còn thì không tặng.",
  },
] as const;
export type GiftModeValue = (typeof GIFT_MODES)[number]["value"];

// Giới hạn chữ = CreatePromotionDto
export const LIMITS = { code: 100, name: 100, description: 200 } as const;

const toNumber = (text: string) => (text.trim() === "" ? null : Number(text));
const toIso = (local: string) => (local ? new Date(local).toISOString() : null);

// Lỗi kiểm sớm (thông báo tiếng Việt cho từng phần); rỗng = gửi được
export function validatePromotionForm(form: PromotionFormValues): string[] {
  const errors: string[] = [];
  if (!form.code.trim()) errors.push("Nhập mã khuyến mãi.");
  if (!form.name.trim()) errors.push("Nhập tên khuyến mãi.");
  if (!form.startedAt) errors.push("Chọn thời gian bắt đầu.");
  if (!form.noEnd && !form.endedAt) errors.push("Chọn thời gian kết thúc hoặc đánh dấu không giới hạn.");
  if (!form.noEnd && form.startedAt && form.endedAt && new Date(form.endedAt) <= new Date(form.startedAt))
    errors.push("Thời gian kết thúc phải sau thời gian bắt đầu.");
  const priority = Number(form.priority);
  if (!Number.isInteger(priority) || priority < 0) errors.push("Ưu tiên là số nguyên ≥ 0.");
  const limit = toNumber(form.usageLimit);
  if (limit !== null && (!Number.isInteger(limit) || limit < 1))
    errors.push("Giới hạn lượt dùng là số nguyên ≥ 1 (để trống = không giới hạn).");
  if (form.rewards.length === 0) errors.push("Cần ít nhất một phần thưởng.");
  form.rules.forEach((rule, i) => {
    const value = toNumber(rule.value);
    if (rule.type === RANK_RULE) {
      if (value === null || !Number.isInteger(value) || value <= 0)
        errors.push(`Điều kiện ${i + 1}: chọn hạng thành viên.`);
    } else if (value === null || Number.isNaN(value) || value < 0)
      errors.push(`Điều kiện ${i + 1}: giá trị phải là số ≥ 0.`);
  });
  form.rewards.forEach((reward, i) => {
    const needs = rewardNeeds(reward.type);
    const value = toNumber(reward.value);
    if (needs === "amount" && (value === null || !(value > 0)))
      errors.push(`Phần thưởng ${i + 1}: số tiền giảm phải > 0.`);
    if (needs === "percent" && (value === null || !(value > 0) || value > 100))
      errors.push(`Phần thưởng ${i + 1}: phần trăm phải trong (0, 100].`);
    if (needs === "gift") {
      if (reward.giftMode === 0 && reward.variantId === null)
        errors.push(`Phần thưởng ${i + 1}: chọn phiên bản quà tặng.`);
      if (reward.giftMode === 1 && reward.productId === null)
        errors.push(`Phần thưởng ${i + 1}: chọn sản phẩm quà tặng.`);
      if (reward.giftMode === 2 && form.targets.length === 0)
        errors.push(`Phần thưởng ${i + 1}: tặng "cùng phiên bản khách mua" cần chọn sản phẩm / danh mục áp dụng.`);
      const qty = toNumber(reward.quantity);
      if (qty === null || !Number.isInteger(qty) || qty < 1)
        errors.push(`Phần thưởng ${i + 1}: số lượng quà là số nguyên ≥ 1.`);
    }
  });
  form.targets.forEach((target, i) => {
    if (target.id === null) errors.push(`Đối tượng ${i + 1}: chưa chọn.`);
  });
  return errors;
}

// Form → body CreatePromotionDto / UpdatePromotionDto (cùng hình)
export function toPromotionPayload(form: PromotionFormValues) {
  return {
    promotionCode: form.code.trim(),
    promotionName: form.name.trim(),
    description: form.description.trim() || null,
    isUserAppliedPromotion: form.userApplied,
    isUnlimitedValidationTime: form.noEnd,
    // Backend chỉ nhận cách kết hợp khi có ≥ 2 điều kiện
    logicalOperator: form.rules.length >= 2 ? form.logicalOperator : null,
    usageLimit: toNumber(form.usageLimit),
    priority: Number(form.priority),
    isStackable: form.stackable,
    channels: form.channels,
    isActive: form.isActive,
    startedAt: toIso(form.startedAt)!,
    endedAt: form.noEnd ? null : toIso(form.endedAt),
    promotionRules: form.rules.map((rule) => ({
      promotionRuleType: rule.type,
      promotionOperator: rule.operator,
      value: Number(rule.value),
    })),
    promotionRewards: form.rewards.map((reward) => {
      const needs = rewardNeeds(reward.type);
      return {
        promotionRewardTypes: reward.type,
        rewardApplicationScope: reward.scope,
        value: needs === "amount" || needs === "percent" ? Number(reward.value) : null,
        maxDiscountAmount: needs === "percent" ? toNumber(reward.maxDiscount) : null,
        productId: needs === "gift" && reward.giftMode !== 2 ? reward.productId : null,
        productVariantId: needs === "gift" && reward.giftMode === 0 ? reward.variantId : null,
        quantity: needs === "gift" ? Number(reward.quantity) : null,
        giftMode: needs === "gift" ? reward.giftMode : 0,
        giftRepeatPerMultiple: needs === "gift" && reward.repeat,
      };
    }),
    promotionTargets: form.targets.map((target) => ({
      categoryId: target.kind === "category" ? target.id : null,
      tagId: target.kind === "tag" ? target.id : null,
      productId: target.kind === "product" ? target.id : null,
      productVariantId: target.kind === "variant" ? target.id : null,
    })),
  };
}

// ISO (UTC) → giá trị ô datetime-local theo giờ trình duyệt
export function toLocalInput(iso: string | null | undefined): string {
  if (!iso) return "";
  const date = new Date(iso);
  if (Number.isNaN(date.getTime())) return "";
  const pad = (n: number) => String(n).padStart(2, "0");
  return `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())}T${pad(date.getHours())}:${pad(date.getMinutes())}`;
}

export type PromotionDetail = {
  promotionId: number;
  promotionCode: string;
  promotionName: string;
  description: string | null;
  usageLimit: number | null;
  logicalOperator: number | null;
  priority: number;
  isStackable: boolean;
  channels: number;
  isActive: boolean;
  voucherCount: number;
  voucherUsedCount: number;
  couponCount: number;
  couponUsedCount: number;
  unlimitedTimeDays: boolean;
  isUserAppliedPromotion: boolean;
  needsActiveCode: boolean;
  startedAt: string;
  endedAt: string | null;
  promotionTargets: {
    promotionTargetId: number;
    targetType: number;
    productVariantId: number | null;
    productId: number | null;
    productName: string | null;
    categoryId: number | null;
    categoryName: string | null;
    tagId: number | null;
    tagName: string | null;
  }[];
  promotionRules: { promotionRuleId: number; promotionRuleType: number; promotionOperator: number; value: string }[];
  promotionRewards: {
    promotionRewardId: number;
    promotionRewardTypes: number;
    rewardApplicationScope?: number;
    value: number | null;
    maxDiscountAmount: number | null;
    productVariantId: number | null;
    productId: number | null;
    productName: string | null;
    productQuantity: number | null;
    giftMode?: number;
    giftRepeatPerMultiple?: boolean;
  }[];
};

// Chi tiết backend → form sửa
export function fromPromotionDetail(detail: PromotionDetail): PromotionFormValues {
  const kind = (t: PromotionDetail["promotionTargets"][number]): TargetKind =>
    t.productVariantId !== null
      ? "variant"
      : t.productId !== null
        ? "product"
        : t.categoryId !== null
          ? "category"
          : "tag";
  return {
    code: detail.promotionCode,
    name: detail.promotionName,
    description: detail.description ?? "",
    userApplied: detail.isUserAppliedPromotion,
    isActive: detail.isActive,
    priority: String(detail.priority),
    stackable: detail.isStackable,
    channels: detail.channels,
    usageLimit: detail.usageLimit === null ? "" : String(detail.usageLimit),
    logicalOperator: detail.logicalOperator ?? 0,
    startedAt: toLocalInput(detail.startedAt),
    endedAt: toLocalInput(detail.endedAt),
    noEnd: detail.endedAt === null,
    rules: detail.promotionRules.map((rule) => ({
      type: rule.promotionRuleType,
      operator: rule.promotionOperator,
      value: String(rule.value),
    })),
    rewards: detail.promotionRewards.map((reward) => ({
      type: reward.promotionRewardTypes,
      scope: reward.rewardApplicationScope ?? 0,
      value: reward.value === null ? "" : String(reward.value),
      maxDiscount: reward.maxDiscountAmount === null ? "" : String(reward.maxDiscountAmount),
      productId: reward.productId,
      variantId: reward.productVariantId,
      quantity: reward.productQuantity === null ? "1" : String(reward.productQuantity),
      giftMode: (reward.giftMode ?? 0) as GiftModeValue,
      repeat: reward.giftRepeatPerMultiple ?? false,
      giftLabel: reward.productName ?? "",
    })),
    targets: detail.promotionTargets.map((target) => {
      const k = kind(target);
      return {
        kind: k,
        id:
          k === "variant"
            ? target.productVariantId
            : k === "product"
              ? target.productId
              : k === "category"
                ? target.categoryId
                : target.tagId,
        productId: target.productId,
        label:
          k === "category"
            ? (target.categoryName ?? `#${target.categoryId}`)
            : k === "tag"
              ? (target.tagName ?? `#${target.tagId}`)
              : k === "product"
                ? (target.productName ?? `#${target.productId}`)
                : `Phiên bản #${target.productVariantId}`,
      };
    }),
  };
}
