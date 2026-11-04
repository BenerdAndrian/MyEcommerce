import { describe, expect, it } from "vitest";
import { toSelections } from "./cart-addons";
import type { ProductAddOnOption } from "./types";

const option = (addOnId: number, inputType: number): ProductAddOnOption => ({
  addOnId,
  name: `A${addOnId}`,
  description: null,
  price: 10_000,
  inputType,
  maxTextLength: 20,
  pricingBasis: 1,
  isRefundable: false,
  available: true,
  choices: [{ choiceId: 9, label: "Đỏ", price: 5_000 }],
});

describe("toSelections", () => {
  const options = [option(1, 0), option(2, 1), option(3, 2)];

  it("chỉ gửi add-on đang bật; chữ đã cắt; lựa chọn có id", () => {
    expect(
      toSelections({ 1: { on: true }, 2: { on: true, text: "  Minh " }, 3: { on: true, choiceId: 9 } }, options),
    ).toEqual([{ addOnId: 1 }, { addOnId: 2, text: "Minh" }, { addOnId: 3, choiceId: 9 }]);
  });

  it("bỏ: tắt, chữ trống, chưa chọn lựa chọn", () => {
    expect(toSelections({ 1: { on: false }, 2: { on: true, text: "  " }, 3: { on: true, choiceId: null } }, options)).toEqual([]);
  });
});
