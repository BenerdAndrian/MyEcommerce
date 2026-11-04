import { describe, expect, it } from "vitest";
import { formatDateTime } from "@/lib/format";
import { deletionNoticeHref, loginNotice } from "./account-deletion-notice";

describe("deletionNoticeHref + loginNotice", () => {
  it("hẹn xóa: đường dẫn mang ngày, trang đăng nhập đọc lại đúng ngày", () => {
    const href = deletionNoticeHref({ closed: false, scheduledAt: "2026-12-04T08:00:00Z" });
    const params = new URL(href, "http://shop.test").searchParams;
    const notice = loginNotice(params.get("notice") ?? undefined, params.get("until") ?? undefined);
    expect(notice?.tone).toBe("info");
    expect(notice?.title).toBe(`Tài khoản sẽ bị xóa vào ${formatDateTime("2026-12-04T08:00:00Z")}.`);
  });

  it("xóa ngay: thông báo đã xóa", () => {
    expect(loginNotice("account-closed")?.title).toBe("Tài khoản đã được xóa.");
    expect(deletionNoticeHref({ closed: true, scheduledAt: null })).toBe("/login?notice=account-closed");
  });

  it("ngày hỏng hoặc thông báo lạ: không hiện ngày / không hiện gì", () => {
    expect(loginNotice("deletion-scheduled", "không-phải-ngày")?.title).toBe("Đã ghi nhận yêu cầu xóa tài khoản.");
    expect(loginNotice("bất-kỳ")).toBeNull();
    expect(loginNotice()).toBeNull();
  });
});
