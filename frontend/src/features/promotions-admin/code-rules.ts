// Form voucher / coupon theo luật thời gian của backend (VoucherService / CouponService):
// - Khuyến mãi CÓ ngày kết thúc → mã phải có ngày kết thúc ≤ ngày đó; voucher không dùng "số ngày hiệu lực sau khi cấp".
// - Khuyến mãi KHÔNG giới hạn → voucher bắt buộc "số ngày hiệu lực sau khi cấp", không đặt ngày kết thúc;
//   coupon thì ngày kết thúc tùy chọn.
export type CodeForm = {
  name: string;
  code: string;
  description: string;
  startedAt: string; // datetime-local
  endedAt: string;
  usageLimit: string;
  validDays: string;
  // Voucher: khách tự lưu ở trang ưu đãi + số lượt lưu tối đa (trống = không giới hạn)
  claimable: boolean;
  claimLimit: string;
};

// Dòng tóm tắt tự lưu của voucher ở màn quản trị
export function claimSummary(v: { isClaimable: boolean; claimLimit: number; claimedCount: number }): string {
  if (!v.isClaimable) return v.claimedCount > 0 ? `Đã tắt tự lưu · ${v.claimedCount} khách đã lưu` : "Chỉ cấp tay";
  return v.claimLimit > 0 ? `Khách tự lưu ${v.claimedCount}/${v.claimLimit}` : `Khách tự lưu ${v.claimedCount} (không giới hạn)`;
}

// promotionEnd: datetime-local của khuyến mãi, null = không giới hạn
export function codeFormErrors(kind: "voucher" | "coupon", form: CodeForm, promotionEnd: string | null): string[] {
  const errors: string[] = [];
  if (kind === "voucher" && !form.name.trim()) errors.push("Nhập tên voucher.");
  if (!form.code.trim()) errors.push("Nhập mã.");
  if (!form.startedAt) errors.push("Chọn thời gian bắt đầu.");
  if (promotionEnd !== null) {
    if (!form.endedAt) errors.push("Khuyến mãi có ngày kết thúc nên mã cũng cần ngày kết thúc.");
    else if (new Date(form.endedAt) > new Date(promotionEnd)) errors.push("Mã không được kết thúc sau khuyến mãi.");
  }
  if (form.startedAt && form.endedAt && new Date(form.endedAt) <= new Date(form.startedAt))
    errors.push("Thời gian kết thúc phải sau thời gian bắt đầu.");
  if (kind === "voucher" && promotionEnd === null) {
    const days = Number(form.validDays);
    if (!Number.isInteger(days) || days < 1) errors.push("Khuyến mãi không giới hạn nên cần số ngày hiệu lực sau khi cấp (≥ 1).");
  }
  if (form.usageLimit.trim() !== "") {
    const limit = Number(form.usageLimit);
    if (!Number.isInteger(limit) || limit < 1) errors.push("Giới hạn là số nguyên ≥ 1 (để trống = không giới hạn).");
  }
  if (kind === "voucher" && form.claimable && form.claimLimit.trim() !== "") {
    const limit = Number(form.claimLimit);
    if (!Number.isInteger(limit) || limit < 1) errors.push("Số lượt lưu là số nguyên ≥ 1 (để trống = không giới hạn).");
  }
  return errors;
}

// Số ngày → TimeSpan JSON của .NET ("7.00:00:00"); trống → null
export function toTimeSpanDays(days: string): string | null {
  const n = Number(days);
  return days.trim() !== "" && Number.isInteger(n) && n > 0 ? `${n}.00:00:00` : null;
}

// Voucher chỉ có một trong hai: ngày kết thúc (khuyến mãi có hạn) hoặc số ngày hiệu lực (khuyến mãi không hạn)
export function codeDates(kind: "voucher" | "coupon", form: CodeForm, promotionEnd: string | null) {
  const iso = (local: string) => (local ? new Date(local).toISOString() : null);
  const voucherNoEnd = kind === "voucher" && promotionEnd === null;
  return {
    startedAt: iso(form.startedAt)!,
    endedAt: voucherNoEnd ? null : iso(form.endedAt),
    validTimeDays: voucherNoEnd ? toTimeSpanDays(form.validDays) : null,
  };
}
