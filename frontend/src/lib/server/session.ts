import "server-only";
import { cookies } from "next/headers";
import { connection } from "next/server";
import { SESSION_COOKIE } from "@/lib/auth/session-cookie";
import { readToken, type SessionUser } from "@/lib/auth/token";
import { serverEnv } from "./env";

// ⚙️ JWT của backend chỉ nằm trong cookie httpOnly: JavaScript trên trình duyệt không đọc được (XSS không lấy cắp được).
// SameSite=Lax + kiểm Origin ở proxy /bff chặn ghi từ trang khác (CSRF).
export { SESSION_COOKIE };

// Kiểm hạn token dùng giờ hiện tại → chỉ được chạy lúc có request thật, không lúc prerender (Cache Components)
async function readSessionToken(): Promise<string | undefined> {
  await connection();
  return (await cookies()).get(SESSION_COOKIE)?.value;
}

export async function getAccessToken(): Promise<string | null> {
  const token = await readSessionToken();
  return token && readToken(token) ? token : null;
}

export async function getSessionUser(): Promise<SessionUser | null> {
  const token = await readSessionToken();
  return token ? readToken(token) : null;
}

export async function setSession(accessToken: string, expiresAt: Date): Promise<void> {
  (await cookies()).set(SESSION_COOKIE, accessToken, {
    httpOnly: true,
    secure: serverEnv().NODE_ENV === "production",
    sameSite: "lax",
    path: "/",
    expires: expiresAt,
  });
}

export async function clearSession(): Promise<void> {
  (await cookies()).delete(SESSION_COOKIE);
}
