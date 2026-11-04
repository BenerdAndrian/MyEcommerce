import { describe, expect, it } from "vitest";
import { slugify } from "./slug";

describe("slugify", () => {
  it("removes Vietnamese accents including đ", () => {
    expect(slugify("Đồ điện tử Hàng Mới")).toBe("do-dien-tu-hang-moi");
  });

  it("collapses symbols and trims dashes", () => {
    expect(slugify("  --Giảm giá 50%!! ")).toBe("giam-gia-50");
  });
});
