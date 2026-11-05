"use client";

import { useInfiniteQuery, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { pollInterval } from "@/features/realtime/realtime-events";
import { useRealtimeLive } from "@/features/realtime/realtime-provider";
import { api } from "@/lib/api/client";
import { toApiError } from "@/lib/api/errors";
import { CHAT_LIVE_FALLBACK_MS, CHAT_POLL_MS, chatFormData, type ChatMessage } from "./chat-api";

// Hộp chat của nhân viên (Admin hoặc người được cấp quyền chat): hàng chờ, nhận, trả lời, trả về hàng chờ, đóng, chặn.
// Quyền thật do backend kiểm (grant theo hàng chờ, chỉ người phụ trách mới trả lời được).

export const ChatStatus = { Pending: 0, Open: 1, Closed: 2 } as const;

export type StaffConversation = {
  id: number;
  customerUserId: number | null;
  storeId: number | null;
  assignedUserId: number | null;
  status: number;
  lastMessageAt: string;
  blocked: boolean;
  lastReadMessageId: number;
  customerReadMessageId: number;
  staffReadMessageId: number;
  customerName: string | null;
  assignedUserName: string | null;
  lastMessageId: number;
  lastMessageText: string | null;
  lastMessageKind: number | null;
};

type MessagePage = { items: ChatMessage[]; nextBeforeId: number | null };

const KEY = ["chat", "staff"] as const;

// Có tin mới mà người đang xem chưa đọc
export const hasUnread = (c: StaffConversation) => c.lastMessageId > c.lastReadMessageId;

// Ai làm được gì trên hội thoại (cùng luật với backend: chỉ người phụ trách — hoặc Admin — mới trả lời / chuyển / đóng)
export function conversationActions(c: StaffConversation, me: { id: number; isAdmin: boolean }) {
  const handler = c.assignedUserId === me.id || me.isAdmin;
  const closed = c.status === ChatStatus.Closed;
  return {
    // Nhận: chỉ hội thoại đang chờ, chưa ai nhận (backend 409 nếu người khác vừa nhận trước)
    canClaim: c.status === ChatStatus.Pending && c.assignedUserId === null,
    // Admin nhận thay hội thoại người khác đang giữ (chuyển cho chính mình)
    canTakeOver: me.isAdmin && !closed && c.assignedUserId !== null && c.assignedUserId !== me.id,
    canReply: !closed && c.status === ChatStatus.Open && c.assignedUserId === me.id,
    canRelease: !closed && handler && c.assignedUserId !== null,
    canClose: !closed && handler,
    canBlock: me.isAdmin,
  };
}

export function useStaffQueue(status: number | null) {
  const live = useRealtimeLive();
  return useQuery({
    queryKey: [...KEY, "queue", status],
    refetchInterval: pollInterval(live, CHAT_POLL_MS, CHAT_LIVE_FALLBACK_MS),
    refetchIntervalInBackground: false,
    queryFn: async () =>
      (
        await api.GET("/api/chat/staff/queue", {
          params: { query: { status: status === null ? undefined : (status as 0), take: 100 } },
        })
      ).data as unknown as StaffConversation[],
  });
}

export function useStaffConversation(id: number | null) {
  const live = useRealtimeLive();
  return useQuery({
    queryKey: [...KEY, "conversation", id],
    enabled: id !== null,
    refetchInterval: pollInterval(live, CHAT_POLL_MS, CHAT_LIVE_FALLBACK_MS),
    queryFn: async () =>
      (await api.GET("/api/chat/conversations/{id}", { params: { path: { id: id! } } }))
        .data as unknown as StaffConversation,
  });
}

export function useStaffMessages(id: number | null) {
  const live = useRealtimeLive();
  return useInfiniteQuery({
    queryKey: [...KEY, "messages", id],
    enabled: id !== null,
    initialPageParam: null as number | null,
    refetchInterval: pollInterval(live, CHAT_POLL_MS, CHAT_LIVE_FALLBACK_MS),
    refetchIntervalInBackground: false,
    queryFn: async ({ pageParam }) =>
      (
        await api.GET("/api/chat/conversations/{id}/messages", {
          params: { path: { id: id! }, query: { beforeId: pageParam ?? undefined, take: 30 } },
        })
      ).data as unknown as MessagePage,
    getNextPageParam: (last) => last.nextBeforeId,
  });
}

export type StaffChatAction =
  | { kind: "claim" }
  | { kind: "release"; storeId: number | null }
  | { kind: "takeOver"; storeId: number | null; userId: number }
  | { kind: "close" }
  | { kind: "block"; blocked: boolean; reason?: string }
  | { kind: "read"; messageId: number };

export function useStaffChatAction(id: number) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (action: StaffChatAction) => {
      const params = { path: { id } };
      switch (action.kind) {
        case "claim":
          return void (await api.POST("/api/chat/staff/conversations/{id}/claim", { params }));
        case "release":
          // Trả về hàng chờ của chính hội thoại (giữ StoreId), bỏ người phụ trách
          return void (await api.POST("/api/chat/staff/conversations/{id}/transfer", {
            params,
            body: { storeId: action.storeId ?? undefined, userId: undefined },
          }));
        case "takeOver":
          return void (await api.POST("/api/chat/staff/conversations/{id}/transfer", {
            params,
            body: { storeId: action.storeId ?? undefined, userId: action.userId },
          }));
        case "close":
          return void (await api.POST("/api/chat/staff/conversations/{id}/close", { params }));
        case "block":
          return void (await api.PUT("/api/admin/chat/conversations/{id}/block", {
            params,
            body: { blocked: action.blocked, reason: action.reason?.trim() || undefined },
          }));
        case "read":
          return void (await api.POST("/api/chat/conversations/{id}/read", {
            params,
            body: { messageId: action.messageId },
          }));
      }
    },
    onSettled: () => queryClient.invalidateQueries({ queryKey: KEY }),
  });
}

// ⚙️ Gửi kèm ClientKey (sinh một lần cho mỗi tin): bấm lại / mạng chập chờn không tạo tin trùng
export function useStaffSend(id: number) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (input: { clientKey: string; text: string; files: File[] }) => {
      const response = await fetch(`/bff/api/chat/staff/conversations/${id}/messages`, {
        method: "POST",
        body: chatFormData(input),
      });
      const body = await response.json().catch(() => null);
      if (!response.ok) throw toApiError(response.status, body);
      return body as ChatMessage;
    },
    onSuccess: () => queryClient.invalidateQueries({ queryKey: KEY }),
  });
}
