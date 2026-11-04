import { NextResponse, type NextRequest } from "next/server";
import { SESSION_COOKIE } from "@/lib/auth/session-cookie";
import { readToken } from "@/lib/auth/token";

// Kiểm "lạc quan" trước khi render: chưa đăng nhập mà vào trang cần đăng nhập → chuyển tới /login?next=…
// /cart không chặn: khách chưa đăng nhập vẫn xem giỏ lưu trên trình duyệt, bấm mua mới cần đăng nhập.
// Chỉ để trải nghiệm mượt; quyền thật vẫn do backend kiểm ở mỗi API, và layout admin kiểm vai trò.

export function proxy(request: NextRequest) {
  const token = request.cookies.get(SESSION_COOKIE)?.value;
  if (token && readToken(token)) return NextResponse.next();

  const login = new URL("/login", request.url);
  login.searchParams.set("next", request.nextUrl.pathname + request.nextUrl.search);
  return NextResponse.redirect(login);
}

export const config = {
  matcher: ["/admin/:path*", "/account/:path*", "/checkout/:path*"],
};
