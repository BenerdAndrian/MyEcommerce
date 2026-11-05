"use client";

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useSession } from "@/features/auth/session-context";
import { pollInterval } from "@/features/realtime/realtime-events";
import { useRealtimeLive } from "@/features/realtime/realtime-provider";
import { api } from "@/lib/api/client";

// Thông báo trong ứng dụng (api/Notification). Số chưa đọc hỏi lại định kỳ khi tab đang mở
// (chưa dùng kênh realtime: BFF chưa chuyển tiếp WebSocket).
export type AppNotification = {
  userNotificationId: number;
  notificationId: number;
  isRead: boolean;
  notificationTitle: string;
  notificationtype: number;
  data: string;
  message: string;
  sentAt: string;
  readAt: string | null;
};

const KEY = ["notifications"] as const;
export const UNREAD_POLL_MS = 60_000;

export function useUnreadCount() {
  const { user } = useSession();
  // Kênh realtime đang sống → có thông báo mới là tải lại ngay; hỏi lại định kỳ chỉ để dự phòng
  const live = useRealtimeLive();
  return useQuery({
    queryKey: [...KEY, "unread", user?.id],
    enabled: !!user,
    refetchInterval: pollInterval(live, UNREAD_POLL_MS),
    refetchIntervalInBackground: false,
    queryFn: async () =>
      ((await api.GET("/api/Notification/me/unread-count")).data as unknown as { unread: number } | undefined)
        ?.unread ?? 0,
  });
}

export function useMyNotifications() {
  return useQuery({
    queryKey: [...KEY, "list"],
    queryFn: async () => {
      const list = ((await api.GET("/api/Notification/me")).data ?? []) as unknown as AppNotification[];
      return [...list].sort((a, b) => b.sentAt.localeCompare(a.sentAt));
    },
  });
}

export function useNotificationAction() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (
      action:
        | { kind: "read"; notificationId: number }
        | { kind: "readAll" }
        | { kind: "delete"; userNotificationId: number }
        | { kind: "clear" },
    ) => {
      switch (action.kind) {
        case "read":
          await api.PATCH("/api/Notification/{notificationId}/Read", {
            params: { path: { notificationId: action.notificationId } },
          });
          return;
        case "readAll":
          await api.PATCH("/api/Notification/ReadAll");
          return;
        case "delete":
          await api.DELETE("/api/Notification/myNotification/{UserNotificationId}", {
            params: { path: { UserNotificationId: action.userNotificationId } },
          });
          return;
        case "clear":
          await api.DELETE("/api/Notification/clear");
          return;
      }
    },
    onSettled: () => queryClient.invalidateQueries({ queryKey: KEY }),
  });
}
