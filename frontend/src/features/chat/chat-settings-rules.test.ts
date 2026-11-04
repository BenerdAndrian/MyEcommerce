import { describe, expect, it } from "vitest";
import { formatDuration, isDayOpen, minutesToTime, timeToMinutes, toggleDay } from "./chat-settings-rules";

describe("cấu hình chat", () => {
  it("ngày mở theo bit DayOfWeek (bit 0 = Chủ nhật)", () => {
    const weekdays = 0b0111110;
    expect(isDayOpen(weekdays, 1)).toBe(true);
    expect(isDayOpen(weekdays, 0)).toBe(false);
    expect(toggleDay(weekdays, 0)).toBe(0b0111111);
    expect(toggleDay(127, 6)).toBe(63);
  });

  it("đổi qua lại phút trong ngày ↔ giờ:phút", () => {
    expect(minutesToTime(540)).toBe("09:00");
    expect(minutesToTime(1440)).toBe("24:00");
    expect(timeToMinutes("09:30")).toBe(570);
    expect(timeToMinutes("24:00")).toBe(1440);
    expect(timeToMinutes("24:01")).toBeNull();
    expect(timeToMinutes("9:75")).toBeNull();
    expect(timeToMinutes("abc")).toBeNull();
  });

  it("thời gian phản hồi dễ đọc", () => {
    expect(formatDuration(null)).toBe("—");
    expect(formatDuration(42)).toBe("42 giây");
    expect(formatDuration(200)).toBe("3 phút 20 giây");
    expect(formatDuration(3900)).toBe("1 giờ 5 phút");
  });
});
