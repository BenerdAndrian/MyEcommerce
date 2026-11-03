import { describe, expect, it } from "vitest";
import { ApiError, toApiError } from "./errors";

describe("toApiError", () => {
  it("dùng message của ExceptionMiddleware và giữ traceId", () => {
    const error = toApiError(409, { message: "Đơn đã được thanh toán.", traceId: "abc" });
    expect(error).toBeInstanceOf(ApiError);
    expect([error.status, error.message, error.traceId, error.isConflict]).toEqual([
      409,
      "Đơn đã được thanh toán.",
      "abc",
      true,
    ]);
  });

  it("đổi lỗi validate ASP.NET sang tên field của form", () => {
    const error = toApiError(400, {
      title: "One or more validation errors occurred.",
      errors: { Password: ["Mật khẩu phải có ít nhất 7 ký tự"], "Items[0].Quantity": ["Số lượng không hợp lệ"] },
    });
    expect(error.fieldErrors).toEqual({
      password: ["Mật khẩu phải có ít nhất 7 ký tự"],
      "items.0.quantity": ["Số lượng không hợp lệ"],
    });
    expect(error.message).toBe("Mật khẩu phải có ít nhất 7 ký tự");
  });

  it("không có body: thông báo mặc định theo mã lỗi", () => {
    expect(toApiError(403, null).message).toBe("Bạn không có quyền thực hiện thao tác này.");
    expect(toApiError(503, "html").message).toBe("Hệ thống đang gặp sự cố, vui lòng thử lại sau.");
  });
});
