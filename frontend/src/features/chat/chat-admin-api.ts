"use client";

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { api, complete } from "@/lib/api/client";

// Cấu hình chat (chỉ Admin): ai được trả lời chat, giờ hỗ trợ + tin tự động ngoài giờ, số liệu xử lý.
// Bật / tắt cả tính năng là cài đặt kinh doanh `Chat.Enabled`.

export type ChatGrant = {
  id: number;
  userId: number | null;
  // Tên đăng nhập (null = quyền cấp theo vai trò / người dùng không còn)
  userName: string | null;
  roleName: string | null;
  storeId: number | null;
  grantedByUserId: number;
  createdAt: string;
};

export type ChatSchedule = {
  utcOffsetMinutes: number;
  openMinute: number;
  closeMinute: number;
  daysMask: number;
  autoReply: string;
};

export type ChatMetrics = {
  from: string;
  to: string;
  closed: {
    staffUserId: number;
    staffUserName?: string | null;
    closedCount: number;
    averageFirstResponseSeconds: number | null;
    averageResolutionSeconds: number;
  }[];
  active: { staffUserId: number | null; count: number }[];
};

const KEY = ["chat", "admin"] as const;

export function useChatGrants() {
  return useQuery({
    queryKey: [...KEY, "grants"],
    queryFn: async () => (await api.GET("/api/admin/chat/grants")).data! satisfies ChatGrant[],
  });
}

export function useChatGrantAction() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (
      action: { kind: "grant"; userId?: number; roleName?: string } | { kind: "revoke"; id: number },
    ) => {
      if (action.kind === "revoke")
        await api.DELETE("/api/admin/chat/grants/{id}", { params: { path: { id: action.id } } });
      else await api.POST("/api/admin/chat/grants", { body: { userId: action.userId, roleName: action.roleName } });
    },
    onSettled: () => queryClient.invalidateQueries({ queryKey: [...KEY, "grants"] }),
  });
}

export function useChatSchedule() {
  return useQuery({
    queryKey: [...KEY, "schedule"],
    queryFn: async () => complete((await api.GET("/api/admin/chat/schedule")).data!) satisfies ChatSchedule,
  });
}

export function useSaveChatSchedule() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (schedule: ChatSchedule) => {
      await api.PUT("/api/admin/chat/schedule", { body: schedule });
    },
    onSettled: () => queryClient.invalidateQueries({ queryKey: [...KEY, "schedule"] }),
  });
}

export function useChatMetrics() {
  return useQuery({
    queryKey: [...KEY, "metrics"],
    queryFn: async () => (await api.GET("/api/admin/chat/metrics")).data! satisfies ChatMetrics,
  });
}
