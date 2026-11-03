import { NextResponse } from "next/server";
import { getSessionUser } from "@/lib/server/session";

// Người dùng hiện tại (từ claim của token) cho Client Component; null = chưa đăng nhập / hết hạn
export async function GET() {
  return NextResponse.json({ user: await getSessionUser() }, { headers: { "Cache-Control": "private, no-store" } });
}
