"use client";

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { PROFILE_QUERY_KEY } from "@/features/account/profile-api";
import { api } from "@/lib/api/client";

// Các thao tác tài khoản của AuthController: đăng ký, mật khẩu, xác thực / đổi email.
// Lỗi HTTP → ApiError (middleware của api client).

export type RegisterInput = { username: string; email: string; password: string };

export async function registerAccount(input: RegisterInput) {
  await api.POST("/api/Auth/register", { body: input });
}

// Backend luôn trả 202 dù email có tài khoản hay không (không dò được email nào đã đăng ký)
export async function requestPasswordReset(email: string) {
  await api.POST("/api/Auth/forgot-password", { body: { email } });
}

export async function resetPassword(token: string, newPassword: string) {
  await api.POST("/api/Auth/reset-password", { body: { token, newPassword } });
}

// Liên kết trong email: /verify-email, /confirm-email-change, /cancel-email-change (?token=)
export type EmailTokenAction = "verify-email" | "confirm-email-change" | "cancel-email-change";

export async function submitEmailToken(action: EmailTokenAction, token: string) {
  const body = { token };
  if (action === "verify-email") await api.POST("/api/Auth/verify-email", { body });
  else if (action === "confirm-email-change") await api.POST("/api/Auth/confirm-email-change", { body });
  else await api.POST("/api/Auth/cancel-email-change", { body });
}

// Đổi mật khẩu làm mọi phiên cũ hết hiệu lực (security stamp) → gọi xong phải đăng nhập lại
export async function changePassword(currentPassword: string, newPassword: string) {
  await api.POST("/api/Auth/change-password", { body: { currentPassword, newPassword } });
}

export function useResendVerification() {
  return useMutation({
    mutationFn: async () => {
      await api.POST("/api/Auth/resend-verification");
    },
  });
}

// Bước 1 đổi email: chỉ gửi liên kết tới email mới, email hiện tại giữ nguyên tới khi xác nhận
export function useRequestEmailChange() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (input: { currentPassword: string; newEmail: string }) => {
      await api.POST("/api/Auth/change-email", { body: input });
    },
    onSuccess: () => queryClient.invalidateQueries({ queryKey: PROFILE_QUERY_KEY }),
  });
}

// Xóa tài khoản: mẫu lý do (không bắt buộc) do cửa hàng cấu hình
export type DeletionReason = { reasonTemplateId: number; title: string; text: string };

export function useDeletionReasons() {
  return useQuery({
    queryKey: ["deletion-reasons"],
    queryFn: async () => (await api.GET("/api/Auth/deletion-reasons")).data as unknown as DeletionReason[],
  });
}

// closed = xóa ngay (cửa hàng không đặt thời gian chờ); còn lại = hẹn xóa vào scheduledAt.
// Backend đăng xuất mọi phiên; còn việc dở (đơn chưa xong, đổi trả, hoàn tiền) → 409 kèm danh sách.
export type DeletionStatus = { closed: boolean; requestedAt: string | null; scheduledAt: string | null; graceDays: number };

export async function requestAccountDeletion(input: {
  currentPassword: string;
  reasonTemplateId?: number | null;
  reason?: string | null;
}) {
  return (await api.POST("/api/Auth/delete-account", { body: input })).data as unknown as DeletionStatus;
}
