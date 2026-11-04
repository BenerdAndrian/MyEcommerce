"use client";

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { api } from "@/lib/api/client";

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
