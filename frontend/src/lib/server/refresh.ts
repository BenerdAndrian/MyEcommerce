import "server-only";
import { readToken } from "@/lib/auth/token";
import { serverEnv } from "./env";

// Gia hạn phiên: đổi refresh token lấy cặp token mới ở backend (POST /api/Auth/refresh).
// Dùng chung cho proxy.ts (trước khi render trang) và route handler /bff (trước khi chuyển tiếp API).

export type SessionTokens = {
  accessToken: string;
  expiresAt: Date;
  refreshToken: string;
  refreshExpiresAt: Date;
};

// Gia hạn sớm khi access token còn dưới ngần này (tránh token hết hạn giữa lúc backend đang xử lý)
const RENEW_BEFORE_MS = 60_000;

export function needsRenewal(accessToken: string | undefined, now = Date.now()): boolean {
  const user = accessToken ? readToken(accessToken, now) : null;
  return !user || user.expiresAt - now <= RENEW_BEFORE_MS;
}

// ⚙️ Nhiều request cùng lúc (nhiều tab, nhiều API song song) chỉ đổi một lần trong tiến trình này;
// backend còn có khoảng ân hạn cho trường hợp nhiều tiến trình cùng đổi một token.
const inFlight = new Map<string, Promise<SessionTokens | null>>();

export function exchangeRefreshToken(refreshToken: string): Promise<SessionTokens | null> {
  const pending = inFlight.get(refreshToken);
  if (pending) return pending;
  const request = callBackend(refreshToken).finally(() => {
    // Giữ kết quả thêm chút cho các request đến ngay sau (cùng cookie cũ), rồi bỏ
    setTimeout(() => inFlight.delete(refreshToken), 10_000);
  });
  inFlight.set(refreshToken, request);
  return request;
}

async function callBackend(refreshToken: string): Promise<SessionTokens | null> {
  let response: Response;
  try {
    response = await fetch(new URL("/api/Auth/refresh", serverEnv().BACKEND_URL), {
      method: "POST",
      headers: { "Content-Type": "application/json", Accept: "application/json" },
      body: JSON.stringify({ refreshToken }),
      cache: "no-store",
    });
  } catch {
    // Backend không tới được: không đăng xuất người dùng vì lỗi mạng tạm thời
    throw new Error("refresh-unreachable");
  }
  if (!response.ok) return null;
  const payload = (await response.json()) as {
    accessToken: string;
    expiresAt: string;
    refreshToken: string;
    refreshExpiresAt: string;
  };
  if (!payload.accessToken || !payload.refreshToken || !readToken(payload.accessToken)) return null;
  return {
    accessToken: payload.accessToken,
    expiresAt: new Date(payload.expiresAt),
    refreshToken: payload.refreshToken,
    refreshExpiresAt: new Date(payload.refreshExpiresAt),
  };
}

// Báo backend thu hồi refresh token khi đăng xuất (lỗi mạng bỏ qua: cookie vẫn bị xóa)
export async function revokeRefreshToken(refreshToken: string): Promise<void> {
  try {
    await fetch(new URL("/api/Auth/logout", serverEnv().BACKEND_URL), {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({ refreshToken }),
      cache: "no-store",
    });
  } catch {
    // bỏ qua
  }
}
