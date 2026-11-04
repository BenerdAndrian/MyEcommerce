import { z } from "zod";

// Quy tắc mật khẩu mới, một chỗ cho đăng ký / đặt lại / đổi mật khẩu.
// Khớp PasswordRules + StringLength(7..100) của backend; backend vẫn kiểm lại.
export const PASSWORD_MIN = 7;
export const PASSWORD_MAX = 100;
export const PASSWORD_HINT = `Ít nhất ${PASSWORD_MIN} ký tự, có chữ thường, chữ in hoa, chữ số và ký tự đặc biệt.`;

export const newPasswordSchema = z
  .string()
  .min(PASSWORD_MIN, `Mật khẩu phải có ít nhất ${PASSWORD_MIN} ký tự.`)
  .max(PASSWORD_MAX, `Mật khẩu tối đa ${PASSWORD_MAX} ký tự.`)
  .regex(/[a-z]/, "Mật khẩu phải có chữ thường.")
  .regex(/[A-Z]/, "Mật khẩu phải có ít nhất 1 chữ in hoa.")
  .regex(/\d/, "Mật khẩu phải có chữ số.")
  .regex(/[^a-zA-Z0-9]/, "Mật khẩu phải có ít nhất 1 ký tự đặc biệt.");

// Cặp ô "Mật khẩu mới" + "Nhập lại": z.object({ ...fields, ...NEW_PASSWORD_FIELDS }).refine(...PASSWORDS_MATCH)
export const NEW_PASSWORD_FIELDS = { newPassword: newPasswordSchema, confirmPassword: z.string() };

export const PASSWORDS_MATCH: [
  (values: { newPassword: string; confirmPassword: string }) => boolean,
  { path: string[]; message: string },
] = [
  (values) => values.newPassword === values.confirmPassword,
  { path: ["confirmPassword"], message: "Mật khẩu nhập lại không khớp." },
];
