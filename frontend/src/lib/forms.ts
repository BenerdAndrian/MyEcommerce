import type { FieldPath, FieldValues, UseFormSetError } from "react-hook-form";
import { ApiError } from "@/lib/api/errors";

// Lỗi validate từ backend (400 kèm errors theo field) → hiện ngay dưới ô tương ứng của form.
// Trả về true nếu đã gắn được ít nhất một lỗi vào field (form không cần hiện thông báo chung nữa).
// `rename`: tên field của backend → tên ô trong form khi hai bên đặt tên khác nhau (vd. password → newPassword).
export function applyServerErrors<T extends FieldValues>(
  error: unknown,
  setError: UseFormSetError<T>,
  rename: Record<string, FieldPath<T>> = {},
): boolean {
  if (!(error instanceof ApiError)) return false;
  const entries = Object.entries(error.fieldErrors);
  for (const [field, messages] of entries) {
    setError(rename[field] ?? (field as FieldPath<T>), { type: "server", message: messages[0] });
  }
  return entries.length > 0;
}
