import { describe, expect, it } from "vitest";
import { pageWindow } from "./link-pagination";

describe("pageWindow", () => {
  it("ít trang: hiện hết", () => {
    expect(pageWindow(2, 3)).toEqual([1, 2, 3]);
  });

  it("nhiều trang: đầu, cuối, quanh trang hiện tại, khoảng trống là null", () => {
    expect(pageWindow(5, 10)).toEqual([1, null, 4, 5, 6, null, 10]);
    expect(pageWindow(1, 10)).toEqual([1, 2, null, 10]);
    expect(pageWindow(10, 10)).toEqual([1, null, 9, 10]);
  });
});
