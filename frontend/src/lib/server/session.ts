import "server-only";
import { cookies } from "next/headers";
import { connection } from "next/server";
import { REFRESH_COOKIE, SESSION_COOKIE } from "@/lib/auth/session-cookie";
import { readToken, type SessionUser } from "@/lib/auth/token";
import { serverEnv } from "./env";
import { exchangeRefreshToken, needsRenewal, revokeRefreshToken, type SessionTokens } from "./refresh";

// ⚙️ JWT của backend và refresh token chỉ nằm trong cookie httpOnly: JavaScript trên trình duyệt không đọc được
// (XSS không lấy cắp được). SameSite=Lax + kiểm Origin ở proxy /bff chặn ghi từ trang khác (CSRF).
export { REFRESH_COOKIE, SESSION_COOKIE };

// Kiểm hạn token dùng giờ hiện tại → chỉ được chạy lúc có request thật, không lúc prerender (Cache Components)
async function readSessionToken(): Promise<string | undefined> {
  await connection();
  return (await cookies()).get(SESSION_COOKIE)?.value;
}

// Chỉ đọc (dùng được khi render Server Component); gia hạn phiên làm ở proxy.ts và các route /bff
export async function getAccessToken(): Promise<string | null> {
  const token = await readSessionToken();
  return token && readToken(token) ? token : null;
}

export async function getSessionUser(): Promise<SessionUser | null> {
  const token = await readSessionToken();
  return token ? readToken(token) : null;
}

export function sessionCookieOptions(expires: Date) {
  return {
    httpOnly: true,
    secure: serverEnv().NODE_ENV === "production",
    sameSite: "lax" as const,
    path: "/",
    expires,
  };
}

// Ghi cặp token sau đăng nhập / gia hạn (chỉ trong Route Handler / Server Action)
export async function setSession(
  tokens: Pick<SessionTokens, "accessToken" | "expiresAt"> & Partial<SessionTokens>,
): Promise<void> {
  const jar = await cookies();
  jar.set(SESSION_COOKIE, tokens.accessToken, sessionCookieOptions(tokens.expiresAt));
  if (tokens.refreshToken && tokens.refreshExpiresAt)
    jar.set(REFRESH_COOKIE, tokens.refreshToken, sessionCookieOptions(tokens.refreshExpiresAt));
}

export async function clearSession(): Promise<void> {
  const jar = await cookies();
  jar.delete(SESSION_COOKIE);
  jar.delete(REFRESH_COOKIE);
}

// Route Handler (/bff): trả access token còn hạn, tự gia hạn bằng refresh token khi sắp / đã hết hạn.
// Refresh token bị từ chối (hết hạn, thu hồi, đổi mật khẩu) → xóa phiên; backend không tới được → giữ nguyên.
export async function getFreshAccessToken(): Promise<string | null> {
  await connection();
  const jar = await cookies();
  const access = jar.get(SESSION_COOKIE)?.value;
  const stillValid = access && readToken(access) ? access : null;
  if (access && !needsRenewal(access)) return access;
  const refresh = jar.get(REFRESH_COOKIE)?.value;
  if (!refresh) return stillValid;
  let renewed: SessionTokens | null;
  try {
    renewed = await exchangeRefreshToken(refresh);
  } catch {
    return stillValid;
  }
  if (!renewed) {
    await clearSession();
    return null;
  }
  await setSession(renewed);
  return renewed.accessToken;
}

// Đăng xuất: thu hồi refresh token ở backend rồi xóa cookie
export async function endSession(): Promise<void> {
  const refresh = (await cookies()).get(REFRESH_COOKIE)?.value;
  if (refresh) await revokeRefreshToken(refresh);
  await clearSession();
}
