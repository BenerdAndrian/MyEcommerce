import { describe, expect, it } from "vitest";
import { addOnPayload, emptyAddOnForm, validateAddOnForm } from "./addon-rules";

describe("validateAddOnForm", () => {
  it("needs a name, a target and a price", () => {
    expect(validateAddOnForm(emptyAddOnForm())).toMatchObject({
      name: "Vui lòng nhập tên dịch vụ.",
      productId: "Nhập mã sản phẩm.",
      price: "Nhập giá (≥ 0).",
    });
  });

  it("checks the text length and the choices of each input type", () => {
    const text = {
      ...emptyAddOnForm({ productId: 1 }),
      name: "Khắc tên",
      price: "20000",
      inputType: 1 as const,
      maxTextLength: "300",
    };
    expect(validateAddOnForm(text)).toEqual({ maxTextLength: "Từ 1 đến 200 ký tự." });

    const choice = { ...emptyAddOnForm({ categoryId: 2 }), name: "Gói quà", inputType: 2 as const };
    expect(validateAddOnForm(choice)).toEqual({ choices: "Cần ít nhất một lựa chọn đang bật." });
  });
});

describe("addOnPayload", () => {
  it("sends only the fields of the chosen type and scope", () => {
    const form = {
      ...emptyAddOnForm({ categoryId: 2 }),
      name: " Gói quà ",
      inputType: 2 as const,
      price: "99",
      maxTextLength: "50",
      maxUnitsPerParcel: "3",
      choices: [{ choiceId: null, label: " Hộp đỏ ", price: "15000", isActive: true }],
    };
    expect(addOnPayload(form)).toMatchObject({
      productId: null,
      categoryId: 2,
      name: "Gói quà",
      price: 0,
      maxTextLength: null,
      maxUnitsPerParcel: null,
      choices: [{ choiceId: null, label: "Hộp đỏ", price: 15000, isActive: true, sortOrder: 0 }],
    });
  });

  it("keeps the per-parcel limit only for replacing packaging", () => {
    const form = {
      ...emptyAddOnForm({ productId: 1 }),
      name: "Hộp",
      price: "0",
      packagingEffect: 2 as const,
      maxUnitsPerParcel: "4",
    };
    expect(addOnPayload(form).maxUnitsPerParcel).toBe(4);
  });
});
