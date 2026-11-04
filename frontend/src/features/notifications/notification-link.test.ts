import { describe, expect, it } from "vitest";
import { notificationHref, parseNotificationData } from "./notification-link";

describe("notificationHref", () => {
  it("khách: đơn, đổi / trả, hoàn tiền về khu tài khoản", () => {
    expect(notificationHref({ entityType: "order", entityId: 7 }, false)).toBe("/account/orders/7");
    expect(notificationHref({ entityType: "afterSale", entityId: 3, orderId: 7 }, false)).toBe("/account/returns/3");
    expect(notificationHref({ entityType: "paymentRefund", orderId: 7 }, false)).toBe("/account/orders/7");
    expect(notificationHref({ entityType: "membership" }, false)).toBe("/account/loyalty");
  });

  it("nhân viên: vào khu quản trị", () => {
    expect(notificationHref({ entityType: "order", entityId: 7 }, true)).toBe("/admin/orders/7");
    expect(notificationHref({ entityType: "packing", entityId: 7 }, true)).toBe("/admin/orders/7");
  });

  it("thiếu id / loại lạ → không có liên kết", () => {
    expect(notificationHref({ entityType: "order" }, false)).toBeNull();
    expect(notificationHref({ entityType: "report", entityId: 1 }, false)).toBeNull();
  });
});

describe("parseNotificationData", () => {
  it("JSON hỏng hoặc rỗng → {}", () => {
    expect(parseNotificationData("{bad")).toEqual({});
    expect(parseNotificationData("")).toEqual({});
    expect(parseNotificationData('{"entityType":"order","entityId":5}')).toEqual({ entityType: "order", entityId: 5 });
  });
});
