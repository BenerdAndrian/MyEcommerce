import { describe, expect, it, vi } from "vitest";
import { toApiError } from "./api/errors";
import { applyServerErrors } from "./forms";

describe("applyServerErrors", () => {
  it("gắn lỗi validate vào ô, đổi tên field khi form đặt tên khác backend", () => {
    const setError = vi.fn();
    const error = toApiError(400, { errors: { Password: ["Quá ngắn"], Email: ["Sai email"] } });

    expect(applyServerErrors(error, setError, { password: "newPassword" })).toBe(true);
    expect(setError).toHaveBeenCalledWith("newPassword", { type: "server", message: "Quá ngắn" });
    expect(setError).toHaveBeenCalledWith("email", { type: "server", message: "Sai email" });
  });

  it("lỗi không theo field (409, lỗi mạng) → false để form hiện thông báo chung", () => {
    const setError = vi.fn();
    expect(applyServerErrors(toApiError(409, { message: "Tên đăng nhập đã tồn tại." }), setError)).toBe(false);
    expect(applyServerErrors(new Error("network"), setError)).toBe(false);
    expect(setError).not.toHaveBeenCalled();
  });
});
