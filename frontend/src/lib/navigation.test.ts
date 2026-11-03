import { describe, expect, it } from "vitest";
import { safeNextPath } from "./navigation";

describe("safeNextPath", () => {
  it("giữ đường dẫn nội bộ", () => {
    expect(safeNextPath("/admin/orders?page=2")).toBe("/admin/orders?page=2");
  });

  it("chặn chuyển hướng ra ngoài", () => {
    for (const next of ["https://evil.com", "//evil.com", "/\\evil.com", "javascript:alert(1)", "", null, undefined]) {
      expect(safeNextPath(next, "/home")).toBe("/home");
    }
  });
});
