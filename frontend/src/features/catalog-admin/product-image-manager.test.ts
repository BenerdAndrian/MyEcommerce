import { describe, expect, it } from "vitest";
import { imageUploadForm } from "./product-image-manager";

describe("imageUploadForm", () => {
  it("names fields like the backend list binding and marks only the first file primary", () => {
    const files = [new File(["a"], "a.png", { type: "image/png" }), new File(["b"], "b.png", { type: "image/png" })];
    const form = imageUploadForm(files, 7, true);
    expect((form.get("productImageDto[0].Image") as File).name).toBe("a.png");
    expect(form.get("productImageDto[0].IsPrimary")).toBe("true");
    expect(form.get("productImageDto[1].IsPrimary")).toBe("false");
    expect(form.get("productImageDto[1].ProductVariantId")).toBe("7");
  });

  it("omits the variant for shared images", () => {
    const form = imageUploadForm([new File(["a"], "a.png", { type: "image/png" })], null, false);
    expect(form.has("productImageDto[0].ProductVariantId")).toBe(false);
    expect(form.get("productImageDto[0].IsPrimary")).toBe("false");
  });
});
