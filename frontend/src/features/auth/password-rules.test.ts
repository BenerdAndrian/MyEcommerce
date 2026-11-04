import { describe, expect, it } from "vitest";
import { z } from "zod";
import { NEW_PASSWORD_FIELDS, newPasswordSchema, PASSWORDS_MATCH } from "./password-rules";

describe("newPasswordSchema", () => {
  it("chấp nhận mật khẩu đủ 4 loại ký tự, từ 7 ký tự", () => {
    expect(newPasswordSchema.safeParse("Abcde1!").success).toBe(true);
  });

  it.each([
    ["Ab1!", "ít nhất 7"],
    ["abcdef1!", "chữ in hoa"],
    ["ABCDEF1!", "chữ thường"],
    ["Abcdefg!", "chữ số"],
    ["Abcdefg1", "ký tự đặc biệt"],
  ])("từ chối %s (%s)", (value, reason) => {
    const result = newPasswordSchema.safeParse(value);
    expect(result.success).toBe(false);
    expect(result.error?.issues.map((issue) => issue.message).join(" ")).toContain(reason);
  });

  it("từ chối quá 100 ký tự", () => {
    expect(newPasswordSchema.safeParse(`Aa1!${"x".repeat(97)}`).success).toBe(false);
  });
});

describe("PASSWORDS_MATCH", () => {
  const schema = z.object(NEW_PASSWORD_FIELDS).refine(...PASSWORDS_MATCH);

  it("gắn lỗi vào ô nhập lại khi không khớp", () => {
    const result = schema.safeParse({ newPassword: "Abcde1!", confirmPassword: "Abcde1?" });
    expect(result.success).toBe(false);
    expect(result.error?.issues[0]?.path).toEqual(["confirmPassword"]);
  });

  it("qua khi khớp", () => {
    expect(schema.safeParse({ newPassword: "Abcde1!", confirmPassword: "Abcde1!" }).success).toBe(true);
  });
});
