// Gợi ý realtime từ /bff/realtime → nhóm dữ liệu (query key prefix của TanStack Query) cần tải lại.
// Một chỗ ánh xạ: thêm loại gợi ý mới = thêm một nhánh ở đây. Gợi ý không chứa dữ liệu, REST vẫn là sự thật.

export type RealtimeEventName = "ready" | "notification" | "changed" | "chat";
export const REALTIME_EVENTS: readonly RealtimeEventName[] = ["ready", "notification", "changed", "chat"];

type Key = readonly unknown[];

const NOTIFICATIONS: Key = ["notifications"];
const ORDERS: Key = ["orders"];
const AFTER_SALES: Key = ["after-sales"];
const CHAT: Key = ["chat"];

export function keysToRefresh(event: RealtimeEventName, data: unknown): Key[] {
  switch (event) {
    // Vừa nối (lần đầu / sau khi rớt): có thể đã lỡ gợi ý → tải lại mọi thứ realtime phụ trách
    case "ready":
      return [NOTIFICATIONS, ORDERS, AFTER_SALES, CHAT];
    case "notification":
      return [NOTIFICATIONS];
    case "changed": {
      const entity = (data as { entity?: unknown } | null)?.entity;
      // Đơn đổi → danh sách + chi tiết + hành trình + hoàn tiền của đơn (cùng prefix "orders")
      if (entity === "order") return [ORDERS];
      // Đổi trả đổi → trang đổi trả + khoản hoàn / trạng thái đơn liên quan
      if (entity === "afterSale") return [AFTER_SALES, ORDERS];
      return [];
    }
    case "chat":
      return [CHAT];
  }
}

// Khi kênh realtime đang sống: hỏi lại thưa (chỉ để tự sửa nếu lỡ gợi ý); mất kênh: hỏi lại như cũ
export const LIVE_FALLBACK_POLL_MS = 5 * 60_000;

export function pollInterval(live: boolean, offlineMs: number, liveMs = LIVE_FALLBACK_POLL_MS): number {
  return live ? Math.max(liveMs, offlineMs) : offlineMs;
}

// Nối lại sau khi kênh bị từ chối / lỗi hẳn: 5 s, 10 s, 20 s … tối đa 2 phút
export function reconnectDelay(attempt: number): number {
  return Math.min(120_000, 5_000 * 2 ** Math.max(0, attempt));
}
