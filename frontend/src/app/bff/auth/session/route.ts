import { NextResponse } from "next/server";
import { readToken } from "@/lib/auth/token";
import { getFreshAccessToken } from "@/lib/server/session";

// Người dùng hiện tại (từ claim của token) cho Client Component; null = chưa đăng nhập / hết hạn
export async function GET() {
  // Gia hạn phiên ở đây luôn: trang mở lại sau khi access token hết hạn vẫn còn đăng nhập
  const token = await getFreshAccessToken();
  return NextResponse.json(
    { user: token ? readToken(token) : null },
    { headers: { "Cache-Control": "private, no-store" } },
  );
}
