import { NextResponse, type NextRequest } from "next/server";
import { REFRESH_COOKIE, SESSION_COOKIE } from "@/lib/auth/session-cookie";
import { readToken } from "@/lib/auth/token";
import { exchangeRefreshToken, needsRenewal } from "@/lib/server/refresh";

// Kiểm "lạc quan" trước khi render: chưa đăng nhập mà vào trang cần đăng nhập → chuyển tới /login?next=…
// /cart không chặn: khách chưa đăng nhập vẫn xem giỏ lưu trên trình duyệt, bấm mua mới cần đăng nhập.
// Chỉ để trải nghiệm mượt; quyền thật vẫn do backend kiểm ở mỗi API, và layout admin kiểm vai trò.
// Access token hết hạn mà còn refresh token → gia hạn ngay tại đây (ghi cookie mới + đưa token mới cho lần render này).

export async function proxy(request: NextRequest) {
  const access = request.cookies.get(SESSION_COOKIE)?.value;
  if (access && !needsRenewal(access)) return NextResponse.next();

  const refresh = request.cookies.get(REFRESH_COOKIE)?.value;
  let rejected = false;
  if (refresh) {
    const renewed = await exchangeRefreshToken(refresh).catch(() => undefined);
    if (renewed) {
      // Server Component của lần render này đọc cookie từ request → thay cookie trong request đi tiếp
      request.cookies.set(SESSION_COOKIE, renewed.accessToken);
      request.cookies.set(REFRESH_COOKIE, renewed.refreshToken);
      const response = NextResponse.next({ request: { headers: request.headers } });
      const options = {
        httpOnly: true,
        secure: process.env.NODE_ENV === "production",
        sameSite: "lax" as const,
        path: "/",
      };
      response.cookies.set(SESSION_COOKIE, renewed.accessToken, { ...options, expires: renewed.expiresAt });
      response.cookies.set(REFRESH_COOKIE, renewed.refreshToken, { ...options, expires: renewed.refreshExpiresAt });
      return response;
    }
    // null = refresh token bị từ chối; undefined = backend không tới được (giữ cookie, còn access token hợp lệ thì cho đi tiếp)
    rejected = renewed === null;
  }
  if (access && readToken(access)) return NextResponse.next();

  const login = new URL("/login", request.url);
  login.searchParams.set("next", request.nextUrl.pathname + request.nextUrl.search);
  const redirect = NextResponse.redirect(login);
  // Refresh token bị từ chối → bỏ cookie cũ
  if (rejected) {
    redirect.cookies.delete(SESSION_COOKIE);
    redirect.cookies.delete(REFRESH_COOKIE);
  }
  return redirect;
}

export const config = {
  matcher: ["/admin/:path*", "/account/:path*", "/checkout/:path*"],
};
