import { NextResponse } from "next/server";
import { isTrustedWrite } from "@/lib/server/csrf";
import { endSession } from "@/lib/server/session";

// Đăng xuất: thu hồi refresh token ở backend + xóa cookie (access token cũ tự hết hạn sau ExpiresAt, tối đa 60 phút)
export async function POST(request: Request) {
  if (!isTrustedWrite(request)) {
    return NextResponse.json({ message: "Yêu cầu không hợp lệ (nguồn gửi không được phép)." }, { status: 403 });
  }
  await endSession();
  return new NextResponse(null, { status: 204 });
}
