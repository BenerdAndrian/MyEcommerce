import { NextResponse } from "next/server";
import { z } from "zod";
import { backendFetch } from "@/lib/server/backend";
import { isTrustedWrite } from "@/lib/server/csrf";
import { setSession } from "@/lib/server/session";
import { readToken } from "@/lib/auth/token";

const body = z.object({ username: z.string().min(1).max(100), password: z.string().min(1).max(200) });

// Đăng nhập: gọi POST /api/Auth/login, giữ JWT + refresh token trong cookie httpOnly, trả về thông tin người dùng (không trả token)
export async function POST(request: Request) {
  if (!isTrustedWrite(request)) {
    return NextResponse.json({ message: "Yêu cầu không hợp lệ (nguồn gửi không được phép)." }, { status: 403 });
  }
  const parsed = body.safeParse(await request.json().catch(() => null));
  if (!parsed.success) {
    return NextResponse.json({ message: "Vui lòng nhập tên đăng nhập và mật khẩu." }, { status: 400 });
  }

  let upstream: Response;
  try {
    upstream = await backendFetch("/api/Auth/login", {
      method: "POST",
      auth: false,
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify(parsed.data),
    });
  } catch {
    return NextResponse.json({ message: "Không kết nối được máy chủ. Vui lòng thử lại." }, { status: 502 });
  }
  const payload = await upstream.json().catch(() => ({}));
  if (!upstream.ok) {
    return NextResponse.json(payload, { status: upstream.status });
  }

  const user = readToken(payload.accessToken);
  if (!user) {
    return NextResponse.json({ message: "Phiên đăng nhập không hợp lệ." }, { status: 502 });
  }
  await setSession({
    accessToken: payload.accessToken,
    expiresAt: new Date(payload.expiresAt),
    refreshToken: payload.refreshToken,
    refreshExpiresAt: payload.refreshExpiresAt ? new Date(payload.refreshExpiresAt) : undefined,
  });
  return NextResponse.json({ user, deletionRequestCancelled: Boolean(payload.deletionRequestCancelled) });
}
