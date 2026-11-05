import { describe, expect, it } from "vitest";
import { avatarFileBlocker } from "./profile-rules";

describe("avatarFileBlocker", () => {
  it("nhận ảnh thường, chặn loại khác, file rỗng và quá lớn", () => {
    expect(avatarFileBlocker({ type: "image/png", size: 1000 })).toBeNull();
    expect(avatarFileBlocker({ type: "image/svg+xml", size: 1000 })).toContain("JPEG");
    expect(avatarFileBlocker({ type: "image/jpeg", size: 0 })).toBe("Chọn một ảnh.");
    expect(avatarFileBlocker({ type: "image/webp", size: 2 * 1024 * 1024 + 1 })).toBe("Ảnh đại diện tối đa 2 MB.");
  });
});
