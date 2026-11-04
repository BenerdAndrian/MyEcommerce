// Luật hiển thị của màn cấu hình chat (hàm thuần, có test). Giờ hỗ trợ lưu ở backend dạng phút trong ngày,
// ngày mở là bit mask theo DayOfWeek của .NET (bit 0 = Chủ nhật … bit 6 = Thứ bảy).

export const WEEK_DAYS = [
  { bit: 1, label: "T2" },
  { bit: 2, label: "T3" },
  { bit: 3, label: "T4" },
  { bit: 4, label: "T5" },
  { bit: 5, label: "T6" },
  { bit: 6, label: "T7" },
  { bit: 0, label: "CN" },
] as const;

export const isDayOpen = (mask: number, bit: number) => (mask & (1 << bit)) !== 0;
export const toggleDay = (mask: number, bit: number) => mask ^ (1 << bit);

// 540 → "09:00"; 1440 (hết ngày) → "24:00"
export function minutesToTime(minutes: number): string {
  const h = Math.floor(minutes / 60);
  const m = minutes % 60;
  return `${String(h).padStart(2, "0")}:${String(m).padStart(2, "0")}`;
}

// "09:30" → 570; sai dạng → null. "24:00" hợp lệ (đóng cuối ngày)
export function timeToMinutes(value: string): number | null {
  const match = /^(\d{1,2}):(\d{2})$/.exec(value.trim());
  if (!match) return null;
  const minutes = Number(match[1]) * 60 + Number(match[2]);
  if (Number(match[2]) > 59 || minutes > 1440) return null;
  return minutes;
}

// Số giây → "3 phút 20 giây" / "1 giờ 5 phút" (số liệu thời gian phản hồi)
export function formatDuration(seconds: number | null): string {
  if (seconds === null || !Number.isFinite(seconds)) return "—";
  const total = Math.round(seconds);
  const h = Math.floor(total / 3600);
  const m = Math.floor((total % 3600) / 60);
  const s = total % 60;
  if (h > 0) return `${h} giờ ${m} phút`;
  if (m > 0) return `${m} phút ${s} giây`;
  return `${s} giây`;
}
