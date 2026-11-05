"use client";

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { api } from "@/lib/api/client";
import { sendForm } from "@/lib/api/form";

// Hồ sơ người dùng hiện tại (GET /api/User/me)
export type Profile = {
  userID: number;
  userName: string;
  email: string | null;
  phoneNumber: string | null;
  phoneVerifiedAt: string | null;
  fullName: string | null;
  avatarUrl: string | null;
  createdAt: string;
  emailConfirmedAt: string | null;
  deletionScheduledAt: string | null;
};

export const PROFILE_QUERY_KEY = ["profile"] as const;

export function useProfile() {
  return useQuery({
    queryKey: PROFILE_QUERY_KEY,
    queryFn: async () => (await api.GET("/api/User/me")).data as unknown as Profile,
  });
}

// Khách tự sửa họ tên (PATCH /api/User/me) → backend trả hồ sơ mới, ghi thẳng vào cache
export function useUpdateProfile() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (input: { fullName: string | null }) =>
      (await api.PATCH("/api/User/me", { body: input })).data as unknown as Profile,
    onSuccess: (profile) => queryClient.setQueryData(PROFILE_QUERY_KEY, profile),
  });
}

// Ảnh đại diện: tải lên (multipart, trường "file") / gỡ; backend trả hồ sơ mới. Ảnh cũ backend tự hẹn xóa.
export function useAvatar() {
  const queryClient = useQueryClient();
  const save = (profile: Profile) => queryClient.setQueryData(PROFILE_QUERY_KEY, profile);
  return {
    upload: useMutation({
      mutationFn: (file: File) => {
        const form = new FormData();
        form.append("file", file);
        return sendForm<Profile>("PUT", "/api/User/me/avatar", form);
      },
      onSuccess: save,
    }),
    remove: useMutation({
      mutationFn: async () => (await api.DELETE("/api/User/me/avatar")).data as unknown as Profile,
      onSuccess: save,
    }),
  };
}

// Đổi / gắn SĐT bằng OTP: xin mã → nhập mã. SĐT đã thuộc tài khoản khác → 409.
export async function requestPhoneCode(phone: string) {
  return (await api.POST("/api/Auth/phone/link/otp", { body: { phone } })).data as unknown as { expiresAt: string };
}

export function useLinkPhone() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (input: { phone: string; code: string }) => {
      await api.POST("/api/Auth/phone/link", { body: input });
    },
    onSuccess: () => queryClient.invalidateQueries({ queryKey: PROFILE_QUERY_KEY }),
  });
}
