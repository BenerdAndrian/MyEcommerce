// Cài đặt kinh doanh (GET api/admin/business-settings): mỗi khóa có giá trị nguyên, mặc định, khoảng cho phép, đơn vị, mô tả.
// Hàm thuần (có test): nhóm theo tiền tố khóa, nhãn đơn vị, kiểm giá trị trước khi gửi (backend vẫn kiểm lại).

export type BusinessSetting = {
  key: string;
  value: number;
  defaultValue: number;
  minValue: number;
  maxValue: number;
  unit: string;
  description: string;
  isOverridden: boolean;
  updatedAt: string | null;
  updatedByUserId: number | null;
};

export type BusinessSettingChange = {
  id: number;
  key: string;
  oldValue: string | null;
  newValue: string;
  changedAt: string;
  changedByUserId: number | null;
  changedByUserName: string | null;
  reason: string | null;
};

// Nhóm của bán hàng online (hiện trước) và nhóm của module tùy chọn (quầy, nhà hàng, nhận tại cửa hàng, mua hàng)
const GROUPS: Record<string, { label: string; optional?: boolean }> = {
  Orders: { label: "Đơn hàng" },
  Shipping: { label: "Giao hàng" },
  Packing: { label: "Đóng gói" },
  AfterSales: { label: "Đổi / trả" },
  Refunds: { label: "Hoàn tiền" },
  Loyalty: { label: "Thành viên & điểm thưởng" },
  Inventory: { label: "Kho" },
  Invoices: { label: "Hóa đơn" },
  Invoice: { label: "Hóa đơn" },
  Accounts: { label: "Tài khoản khách" },
  Chat: { label: "Chat với khách" },
  Pickup: { label: "Nhận tại cửa hàng", optional: true },
  Pos: { label: "Bán tại quầy (POS)", optional: true },
  DineIn: { label: "Nhà hàng: bàn & đặt chỗ", optional: true },
  Food: { label: "Nhà hàng: món & phụ thu", optional: true },
  Purchasing: { label: "Mua hàng", optional: true },
};

export type SettingGroup = { label: string; optional: boolean; settings: BusinessSetting[] };

export function groupSettings(settings: BusinessSetting[]): SettingGroup[] {
  const groups = new Map<string, SettingGroup>();
  const order = Object.values(GROUPS).map((group) => group.label);
  for (const setting of settings) {
    const prefix = setting.key.split(".")[0];
    const meta = GROUPS[prefix] ?? { label: prefix, optional: false };
    const group = groups.get(meta.label) ?? { label: meta.label, optional: meta.optional ?? false, settings: [] };
    group.settings.push(setting);
    groups.set(meta.label, group);
  }
  // Nhóm đã biết theo thứ tự khai báo, nhóm lạ (khóa mới của backend) xếp cuối
  return [...groups.values()].sort((a, b) => rank(order, a.label) - rank(order, b.label));
}

const rank = (order: string[], label: string) => (order.includes(label) ? order.indexOf(label) : order.length);

const UNITS: Record<string, string> = {
  days: "ngày",
  hours: "giờ",
  minutes: "phút",
  months: "tháng",
  percent: "%",
  permille: "‰",
  currency: "₫",
  points: "điểm",
  portions: "phần",
  units: "đơn vị",
  images: "ảnh",
  messages: "tin / phút",
  count: "lần",
  MB: "MB",
};

export const unitLabel = (unit: string) => UNITS[unit] ?? "";
export const isFlag = (setting: BusinessSetting) => setting.unit === "flag";

// Lỗi tiếng Việt hoặc null nếu hợp lệ
export function validateSetting(setting: BusinessSetting, raw: string, reason: string): string | null {
  const value = Number(raw);
  if (raw.trim() === "" || !Number.isInteger(value)) return "Nhập một số nguyên.";
  if (value < setting.minValue || value > setting.maxValue)
    return `Giá trị phải từ ${setting.minValue.toLocaleString("vi-VN")} đến ${setting.maxValue.toLocaleString("vi-VN")}.`;
  if (value === setting.value) return "Giá trị chưa thay đổi.";
  if (reason.trim().length < 3) return "Ghi lý do thay đổi (ít nhất 3 ký tự).";
  return null;
}

// Hiển thị giá trị: cờ → Bật / Tắt; còn lại số + đơn vị
export function formatSettingValue(setting: BusinessSetting, value: number | string | null): string {
  if (value === null || value === "") return "—";
  const number = Number(value);
  if (isFlag(setting)) return number === 1 ? "Bật" : "Tắt";
  const unit = unitLabel(setting.unit);
  return `${Number.isFinite(number) ? number.toLocaleString("vi-VN") : value}${unit ? ` ${unit}` : ""}`;
}
