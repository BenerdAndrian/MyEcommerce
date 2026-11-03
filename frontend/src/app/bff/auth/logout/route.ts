import { NextResponse } from "next/server";
import { isTrustedWrite } from "@/lib/server/csrf";
import { clearSession } from "@/lib/server/session";

// Đăng xuất: xóa cookie phiên (JWT backend không lưu trạng thái; token cũ tự hết hạn sau ExpiresAt)
export async function POST(request: Request) {
  if (!isTrustedWrite(request)) {
    return NextResponse.json({ message: "Yêu cầu không hợp lệ (nguồn gửi không được phép)." }, { status: 403 });
  }
  await clearSession();
  return new NextResponse(null, { status: 204 });
}
