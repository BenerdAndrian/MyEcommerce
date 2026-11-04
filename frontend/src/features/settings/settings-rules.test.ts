import { describe, expect, it } from "vitest";
import { formatSettingValue, groupSettings, unitLabel, validateSetting, type BusinessSetting } from "./settings-rules";

const setting = (key: string, patch: Partial<BusinessSetting> = {}): BusinessSetting => ({
  key,
  value: 60,
  defaultValue: 60,
  minValue: 5,
  maxValue: 1440,
  unit: "minutes",
  description: "",
  isOverridden: false,
  updatedAt: null,
  updatedByUserId: null,
  ...patch,
});

describe("cài đặt kinh doanh", () => {
  it("nhóm theo tiền tố: bán online trước, module tùy chọn đánh dấu, khóa lạ xếp cuối", () => {
    const groups = groupSettings([
      setting("Pos.SplitPaymentEnabled"),
      setting("New.Thing"),
      setting("Orders.UnpaidOnlineTimeoutMinutes"),
      setting("AfterSales.RequestWindowDays"),
    ]);
    expect(groups.map((g) => g.label)).toEqual(["Đơn hàng", "Đổi / trả", "Bán tại quầy (POS)", "New"]);
    expect(groups.find((g) => g.label === "Bán tại quầy (POS)")?.optional).toBe(true);
    expect(groups[0].optional).toBe(false);
  });

  it("kiểm giá trị: số nguyên trong khoảng, phải đổi, phải có lý do", () => {
    const s = setting("Orders.UnpaidOnlineTimeoutMinutes");
    expect(validateSetting(s, "abc", "lý do")).toBe("Nhập một số nguyên.");
    expect(validateSetting(s, "1.5", "lý do")).toBe("Nhập một số nguyên.");
    expect(validateSetting(s, "2", "lý do")).toContain("từ 5 đến 1.440");
    expect(validateSetting(s, "60", "lý do")).toBe("Giá trị chưa thay đổi.");
    expect(validateSetting(s, "90", "  ")).toContain("lý do");
    expect(validateSetting(s, "90", "Khách cần thêm thời gian")).toBeNull();
  });

  it("hiển thị giá trị theo đơn vị; cờ thành Bật / Tắt", () => {
    expect(formatSettingValue(setting("Chat.Enabled", { unit: "flag" }), 1)).toBe("Bật");
    expect(formatSettingValue(setting("Chat.Enabled", { unit: "flag" }), "0")).toBe("Tắt");
    expect(formatSettingValue(setting("Refunds.AutoPayoutMaxAmount", { unit: "currency" }), 2000000)).toBe(
      "2.000.000 ₫",
    );
    expect(formatSettingValue(setting("x", { unit: "mode" }), 2)).toBe("2");
    expect(unitLabel("percent")).toBe("%");
  });
});
