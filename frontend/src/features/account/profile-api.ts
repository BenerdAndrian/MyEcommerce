"use client";

import { useQuery } from "@tanstack/react-query";
import { api } from "@/lib/api/client";

// Hồ sơ người dùng hiện tại (GET /api/User/me)
export type Profile = {
  userID: number;
  userName: string;
  email: string | null;
  phoneNumber: string | null;
  fullName: string | null;
  avatarUrl: string | null;
  createdAt: string;
  emailConfirmedAt: string | null;
  deletionScheduledAt: string | null;
};

export function useProfile() {
  return useQuery({
    queryKey: ["profile"],
    queryFn: async () => (await api.GET("/api/User/me")).data as unknown as Profile,
  });
}
