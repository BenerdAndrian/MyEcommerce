import { describe, expect, it } from "vitest";
import { toFormData } from "./form";

describe("toFormData", () => {
  it("skips empty values and stringifies the rest", () => {
    const form = toFormData({ weight: 300, description: null, active: true, note: undefined });
    expect(form.get("weight")).toBe("300");
    expect(form.get("active")).toBe("true");
    expect(form.has("description")).toBe(false);
    expect(form.has("note")).toBe(false);
  });
});
