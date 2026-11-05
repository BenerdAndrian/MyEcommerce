"use client";

import { useInfiniteQuery, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { pollInterval } from "@/features/realtime/realtime-events";
import { useRealtimeLive } from "@/features/realtime/realtime-provider";
import { api } from "@/lib/api/client";
import { ApiError, toApiError } from "@/lib/api/errors";

// Chat khách ↔ shop (module tùy chọn, shop có thể tắt → backend 404 "Tính năng chat chưa được bật").
// Mỗi khách một cuộc trò chuyện; tin mới hỏi lại định kỳ khi trang đang mở (chưa nối realtime qua BFF).

export const ChatSenderKind = { Customer: 0, Staff: 1, System: 2, Bot: 3 } as const;
export const ChatContextKind = { Order: 0, Reservation: 1, AfterSale: 2, Product: 3, Store: 4 } as const;

export type ChatMessage = {
  id: number;
  conversationId: number;
  senderUserId: number | null;
  kind: number;
  text: string | null;
  contextKind: number | null;
  contextId: number | null;
  createdAt: string;
  expectedReplyAt: string | null;
  unavailable: boolean;
  attachments: { id: number; contentType: string; sizeBytes: number }[];
};

type MessagePage = { items: ChatMessage[]; nextBeforeId: number | null };

export const CHAT_POLL_MS = 8_000;
// Kênh realtime đang sống: tin mới tới qua gợi ý "chat", hỏi lại mỗi phút chỉ để dự phòng
export const CHAT_LIVE_FALLBACK_MS = 60_000;
const KEY = ["chat", "me"] as const;

// null = chưa có cuộc trò chuyện; "disabled" = shop tắt chat
export function useMyConversation() {
  return useQuery({
    queryKey: [...KEY, "conversation"],
    retry: false,
    queryFn: async () => {
      try {
        return ((await api.GET("/api/chat/me")).data ?? null) as unknown as {
          id: number;
          status: number;
          blocked: boolean;
        } | null;
      } catch (error) {
        if (error instanceof ApiError && error.status === 404) return "disabled" as const;
        throw error;
      }
    },
  });
}

// Trang mới nhất trước (backend trả mới → cũ); "xem tin cũ hơn" dùng nextBeforeId
export function useMyMessages(enabled: boolean) {
  const live = useRealtimeLive();
  return useInfiniteQuery({
    queryKey: [...KEY, "messages"],
    enabled,
    initialPageParam: null as number | null,
    refetchInterval: pollInterval(live, CHAT_POLL_MS, CHAT_LIVE_FALLBACK_MS),
    refetchIntervalInBackground: false,
    queryFn: async ({ pageParam }) =>
      (
        await api.GET("/api/chat/me/messages", {
          params: { query: { beforeId: pageParam ?? undefined, take: 30 } },
        })
      ).data as unknown as MessagePage,
    getNextPageParam: (last) => last.nextBeforeId,
  });
}

// Các trang (mới → cũ) → một danh sách cũ → mới, bỏ trùng theo id
export function flattenMessages(pages: MessagePage[] | undefined): ChatMessage[] {
  const byId = new Map<number, ChatMessage>();
  for (const page of pages ?? []) for (const m of page.items) byId.set(m.id, m);
  return [...byId.values()].sort((a, b) => a.id - b.id);
}

export function chatFormData(input: {
  clientKey: string;
  text: string;
  files: File[];
  contextKind?: number;
  contextId?: number;
}) {
  const form = new FormData();
  form.append("ClientKey", input.clientKey);
  if (input.text.trim()) form.append("Text", input.text.trim());
  if (input.contextKind !== undefined && input.contextId !== undefined) {
    form.append("ContextKind", String(input.contextKind));
    form.append("ContextId", String(input.contextId));
  }
  for (const file of input.files) form.append("Files", file);
  return form;
}

// ⚙️ Gửi kèm ClientKey (sinh một lần cho mỗi tin): bấm lại / mạng chập chờn không tạo tin trùng
export function useSendMessage() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (input: {
      clientKey: string;
      text: string;
      files: File[];
      contextKind?: number;
      contextId?: number;
    }) => {
      const response = await fetch("/bff/api/chat/me/messages", { method: "POST", body: chatFormData(input) });
      const body = await response.json().catch(() => null);
      if (!response.ok) throw toApiError(response.status, body);
      return body as ChatMessage;
    },
    onSuccess: () => queryClient.invalidateQueries({ queryKey: KEY }),
  });
}

// Ảnh đính kèm là tệp riêng tư: xin link tải có hạn khi khách mở
export async function attachmentUrl(attachmentId: number): Promise<string> {
  const data = (await api.GET("/api/chat/attachments/{id}/download", { params: { path: { id: attachmentId } } }))
    .data as unknown as { url: string };
  return data.url;
}
