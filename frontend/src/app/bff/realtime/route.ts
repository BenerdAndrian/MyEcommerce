import type * as SignalR from "@microsoft/signalr";
import { NextResponse, type NextRequest } from "next/server";
import { readToken } from "@/lib/auth/token";
import { serverEnv } from "@/lib/server/env";
import { getFreshAccessToken } from "@/lib/server/session";

// Cầu realtime của BFF: trình duyệt mở MỘT luồng Server-Sent Events (GET /bff/realtime); server Next nối tới các hub
// SignalR của backend bằng token trong cookie httpOnly rồi chuyển gợi ý sang SSE. Token không bao giờ tới trình duyệt,
// không cần CORS, hub backend giữ nguyên. Gợi ý không chứa dữ liệu ("tải lại thứ này"): REST vẫn là sự thật.
//
// Sự kiện gửi trình duyệt (realtime-events.ts xử lý):
//   ready         đã nối xong → trình duyệt tải lại mọi thứ có thể đã lỡ
//   notification  có thông báo mới (NotificationHub "notification")
//   changed       { entity: "order" | "afterSale", id } đơn / đổi trả của chính khách đổi (NotificationHub "changed")
//   chat          { conversationId } hội thoại hỗ trợ có tin / trạng thái mới (ChatHub "changed")
// Hub đóng / token sắp hết hạn → đóng luồng; EventSource tự nối lại và lấy token mới từ cookie.

// Bản Node của SignalR require động ws / eventsource / node-fetch / fetch-cookie: bundler không đóng gói được, còn
// serverExternalPackages làm dev server tải lại trang liên tục, createRequire bị bundler thay bằng shim (thử 2026-11-05)
// → lấy require thật của Node qua process.getBuiltinModule (Node ≥ 22.3) rồi nạp lúc chạy, từ thư mục dự án
const nodeRequire = process.getBuiltinModule("node:module").createRequire(`${process.cwd()}/package.json`);
const { HubConnectionBuilder, LogLevel } = nodeRequire("@microsoft/signalr") as typeof SignalR;

const HEARTBEAT_MS = 25_000;
// Đóng trước khi token hết hạn một chút để lần nối lại dùng cookie mới
const EXPIRY_MARGIN_MS = 30_000;

function hub(base: string, path: string, token: string): SignalR.HubConnection {
  return new HubConnectionBuilder()
    .withUrl(`${base}${path}`, { accessTokenFactory: () => token })
    .configureLogging(LogLevel.None)
    .build();
}

export async function GET(request: NextRequest) {
  const token = await getFreshAccessToken();
  const user = token ? readToken(token) : null;
  if (!token || !user) {
    return NextResponse.json({ message: "Chưa đăng nhập." }, { status: 401 });
  }

  const base = serverEnv().BACKEND_URL.replace(/\/$/, "");
  const notifications = hub(base, "/hubs/notifications", token);
  const chat = hub(base, "/hubs/chat", token);

  // Nối trước khi trả luồng: backend không nhận → trả lỗi thường (EventSource dừng, trình duyệt quay về hỏi lại định kỳ)
  try {
    await notifications.start();
  } catch {
    return NextResponse.json({ message: "Không kết nối được kênh cập nhật." }, { status: 502 });
  }
  // Chat là module tùy chọn: không nối được thì vẫn phục vụ thông báo / đơn hàng
  const chatConnected = await chat.start().then(
    () => true,
    () => false,
  );

  const encoder = new TextEncoder();
  let closed = false;
  let heartbeat: ReturnType<typeof setInterval> | undefined;
  let expiry: ReturnType<typeof setTimeout> | undefined;

  const stream = new ReadableStream<Uint8Array>({
    start(controller) {
      const write = (text: string) => {
        if (closed) return;
        try {
          controller.enqueue(encoder.encode(text));
        } catch {
          close();
        }
      };
      const send = (event: string, data: unknown) => write(`event: ${event}\ndata: ${JSON.stringify(data)}\n\n`);
      const close = () => {
        if (closed) return;
        closed = true;
        clearInterval(heartbeat);
        clearTimeout(expiry);
        void notifications.stop();
        void chat.stop();
        try {
          controller.close();
        } catch {
          // luồng đã đóng phía trình duyệt
        }
      };

      request.signal.addEventListener("abort", close);
      notifications.onclose(close);
      if (chatConnected) chat.onclose(close);

      notifications.on("notification", () => send("notification", {}));
      notifications.on("changed", (hint: { entity?: unknown; id?: unknown }) =>
        send("changed", { entity: String(hint?.entity ?? ""), id: Number(hint?.id) || null }),
      );
      chat.on("changed", (hint: { conversationId?: unknown }) =>
        send("chat", { conversationId: Number(hint?.conversationId) || null }),
      );

      // Trình duyệt chờ 5 s trước khi tự nối lại; ping giữ kết nối qua proxy
      write("retry: 5000\n\n");
      send("ready", { chat: chatConnected });
      heartbeat = setInterval(() => write(": ping\n\n"), HEARTBEAT_MS);
      expiry = setTimeout(close, Math.max(0, user.expiresAt - Date.now() - EXPIRY_MARGIN_MS));
    },
    cancel() {
      closed = true;
      clearInterval(heartbeat);
      clearTimeout(expiry);
      void notifications.stop();
      void chat.stop();
    },
  });

  return new Response(stream, {
    headers: {
      "Content-Type": "text/event-stream; charset=utf-8",
      "Cache-Control": "no-cache, no-store, no-transform",
      Connection: "keep-alive",
      "X-Accel-Buffering": "no",
    },
  });
}
