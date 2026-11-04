import { describe, expect, it } from "vitest";
import { buildSchema } from "./entity-manager";

const schema = buildSchema([
  { name: "name", label: "Tên", max: 5, required: true },
  { name: "note", label: "Ghi chú", max: 3 },
]);

describe("buildSchema", () => {
  it("requires required fields after trimming", () => {
    const result = schema.safeParse({ name: "   ", note: "" });
    expect(result.success).toBe(false);
    expect(result.error?.issues[0]).toMatchObject({ path: ["name"], message: "Vui lòng nhập tên." });
  });

  it("enforces max length and trims values", () => {
    expect(schema.safeParse({ name: "abc", note: "toolong" }).success).toBe(false);
    expect(schema.parse({ name: " abc ", note: "" })).toEqual({ name: "abc", note: "" });
  });
});
