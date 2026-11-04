import { ORDER_STATUS, OrderStatus, type OrderStatusValue } from "@/features/orders/order-status";

// Luật hiển thị của trang Tổng quan (hàm thuần, có test). Backend nhận from / to = ngày của cửa hàng (yyyy-MM-dd).

export const RANGE_PRESETS = [
  { key: "7d", label: "7 ngày" },
  { key: "30d", label: "30 ngày" },
  { key: "90d", label: "90 ngày" },
  { key: "month", label: "Tháng này" },
  { key: "year", label: "Năm nay" },
] as const;

export type RangeKey = (typeof RANGE_PRESETS)[number]["key"];
export type DateRange = { from: string; to: string };

const iso = (date: Date) =>
  `${date.getFullYear()}-${String(date.getMonth() + 1).padStart(2, "0")}-${String(date.getDate()).padStart(2, "0")}`;

// Khoảng ngày của một lựa chọn, tính theo ngày hôm nay của trình duyệt (cùng múi giờ cửa hàng trong thực tế)
export function rangeFor(key: RangeKey, today: Date): DateRange {
  const to = iso(today);
  const start = new Date(today.getFullYear(), today.getMonth(), today.getDate());
  if (key === "month") start.setDate(1);
  else if (key === "year") start.setMonth(0, 1);
  else start.setDate(start.getDate() - (Number.parseInt(key, 10) - 1));
  return { from: iso(start), to };
}

export const daysBetween = ({ from, to }: DateRange) =>
  Math.round((Date.parse(`${to}T00:00:00Z`) - Date.parse(`${from}T00:00:00Z`)) / 86_400_000) + 1;

// Kỳ của biểu đồ: ≤ 31 ngày theo ngày, ≤ 120 ngày theo tuần, dài hơn theo tháng (backend chỉ nhận day | week | month)
export function groupByFor(range: DateRange): "day" | "week" | "month" {
  const days = daysBetween(range);
  return days <= 31 ? "day" : days <= 120 ? "week" : "month";
}

// Nhãn trục kỳ: ngày "29/10", tuần "Tuần 27/10", tháng "Th10/2026"
export function periodLabel(periodStart: string, groupBy: string): string {
  const [year, month, day] = periodStart.split("-");
  if (groupBy === "month") return `Th${Number(month)}/${year}`;
  if (groupBy === "week") return `Tuần ${day}/${month}`;
  return `${day}/${month}`;
}

// Thang trục y "đẹp" (1 / 2 / 5 × 10^n) phủ cả giá trị âm (ngày hoàn tiền nhiều hơn thu); luôn chứa 0
export function niceScale(values: number[], ticks = 4): { min: number; max: number; step: number } {
  const hi = Math.max(0, ...values);
  const lo = Math.min(0, ...values);
  // Không có số liệu (toàn 0): trục tối thiểu, tránh chia cho 0 khi vẽ
  if (hi === 0 && lo === 0) return { min: 0, max: 1, step: 1 };
  const span = hi - lo;
  const raw = span / ticks;
  const magnitude = 10 ** Math.floor(Math.log10(raw));
  const step = [1, 2, 5, 10].map((m) => m * magnitude).find((s) => s >= raw) ?? 10 * magnitude;
  return { min: Math.floor(lo / step) * step, max: Math.ceil(hi / step) * step, step };
}

// Tiền rút gọn cho nhãn trục: 1.500.000 → "1,5 tr", 2.000.000.000 → "2 tỷ"
export function compactMoney(value: number): string {
  const abs = Math.abs(value);
  const sign = value < 0 ? "−" : "";
  const fmt = (n: number) => n.toLocaleString("vi-VN", { maximumFractionDigits: 1 });
  if (abs >= 1e9) return `${sign}${fmt(abs / 1e9)} tỷ`;
  if (abs >= 1e6) return `${sign}${fmt(abs / 1e6)} tr`;
  if (abs >= 1e3) return `${sign}${fmt(abs / 1e3)} k`;
  return `${sign}${fmt(abs)}`;
}

// ordersByStatus của backend dùng tên enum ("Delivered") → nhãn tiếng Việt dùng chung với màn đơn hàng, nhiều đơn trước
export function statusBreakdown(byStatus: Record<string, number>): { label: string; count: number }[] {
  return Object.entries(byStatus)
    .map(([name, count]) => {
      const value = OrderStatus[name as keyof typeof OrderStatus] as OrderStatusValue | undefined;
      return { label: value === undefined ? name : ORDER_STATUS[value].label, count };
    })
    .sort((a, b) => b.count - a.count);
}
