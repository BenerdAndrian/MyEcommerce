import { NextResponse, type NextRequest } from "next/server";
import { applyClientIp } from "@/lib/server/client-ip";
import { isTrustedWrite } from "@/lib/server/csrf";
import { serverEnv } from "@/lib/server/env";
import { clearSession, getFreshAccessToken } from "@/lib/server/session";

// BFF (backend-for-frontend): trình duyệt gọi /bff/api/..., server Next gắn token từ cookie httpOnly rồi chuyển tới backend.
// Nhờ vậy: token không lộ ra JavaScript, không cần CORS, một chỗ duy nhất xử lý phiên hết hạn.

// Header không chuyển tiếp (hop-by-hop, hoặc do proxy tự đặt lại)
const DROPPED_REQUEST_HEADERS = [
  "host",
  "connection",
  "cookie",
  "authorization",
  "content-length",
  "origin",
  "referer",
  // Header proxy do trình duyệt tự gửi được → bỏ; IP người dùng đặt lại bằng applyClientIp (chỉ khi tin được)
  "x-forwarded-for",
  "x-forwarded-host",
  "x-forwarded-port",
  "x-forwarded-proto",
];
const DROPPED_RESPONSE_HEADERS = [
  "connection",
  "transfer-encoding",
  "content-encoding",
  "content-length",
  "set-cookie",
];

async function forward(request: NextRequest, { params }: { params: Promise<{ path: string[] }> }) {
  if (!isTrustedWrite(request)) {
    return NextResponse.json({ message: "Yêu cầu không hợp lệ (nguồn gửi không được phép)." }, { status: 403 });
  }

  const { path } = await params;
  // Chỉ chuyển tiếp tới /api/... của backend (không mở swagger, health, hub qua đường này)
  if (path[0] !== "api") {
    return NextResponse.json({ message: "Không tìm thấy." }, { status: 404 });
  }

  const target = new URL(path.map(encodeURIComponent).join("/"), serverEnv().BACKEND_URL.replace(/\/?$/, "/"));
  target.search = request.nextUrl.search;

  const headers = new Headers(request.headers);
  DROPPED_REQUEST_HEADERS.forEach((name) => headers.delete(name));
  applyClientIp(headers, request.headers.get("x-forwarded-for"));
  // Access token sắp / đã hết hạn → gia hạn bằng refresh token trước khi gọi backend
  const token = await getFreshAccessToken();
  if (token) headers.set("Authorization", `Bearer ${token}`);

  const hasBody = !["GET", "HEAD"].includes(request.method);
  // Đọc hết body rồi mới gửi (không stream): fetch của Node gặp 401 với body dạng stream thì ném lỗi
  // "expected non-null body source" → trước đây phiên hết hạn khi bấm lưu hiện "Không kết nối được máy chủ".
  // Body lớn nhất là ảnh tải lên (vài MB) nên đệm trong bộ nhớ là chấp nhận được.
  const body = hasBody ? await request.arrayBuffer() : undefined;
  let upstream: Response;
  try {
    upstream = await fetch(target, {
      method: request.method,
      headers,
      body,
      redirect: "manual",
      cache: "no-store",
    });
  } catch {
    return NextResponse.json({ message: "Không kết nối được máy chủ. Vui lòng thử lại." }, { status: 502 });
  }

  // Token hết hạn / bị thu hồi (đổi mật khẩu): xóa cookie để giao diện chuyển về trạng thái chưa đăng nhập
  if (upstream.status === 401 && token) await clearSession();

  const responseHeaders = new Headers(upstream.headers);
  DROPPED_RESPONSE_HEADERS.forEach((name) => responseHeaders.delete(name));
  return new NextResponse(upstream.body, { status: upstream.status, headers: responseHeaders });
}

export { forward as GET, forward as POST, forward as PUT, forward as PATCH, forward as DELETE };
