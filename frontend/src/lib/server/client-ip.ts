import "server-only";
import { headers } from "next/headers";
import { serverEnv } from "./env";

// IP thật của người dùng để backend giới hạn tần suất theo người (không phải theo IP máy chủ Next) và gửi cho cổng thanh toán.
// Chỉ tin phần X-Forwarded-For do proxy tin cậy ghi thêm: mỗi proxy nối IP nó nhìn thấy vào cuối danh sách,
// nên IP người dùng là mục thứ `hops` tính từ cuối. Phần đầu danh sách do trình duyệt tự gửi được → không dùng.
export function clientIpFrom(forwardedFor: string | null, hops: number): string | null {
  if (hops <= 0 || !forwardedFor) return null;
  const entries = forwardedFor
    .split(",")
    .map((entry) => entry.trim())
    .filter(Boolean);
  const ip = entries[entries.length - hops];
  return ip && /^[0-9a-fA-F:.]+$/.test(ip) ? ip : null;
}

// Gắn vào request gửi backend: luôn xóa X-Forwarded-For nhận từ ngoài, chỉ đặt lại khi xác định được IP tin cậy
export function applyClientIp(outgoing: Headers, forwardedFor: string | null): void {
  outgoing.delete("x-forwarded-for");
  const ip = clientIpFrom(forwardedFor, serverEnv().TRUSTED_PROXY_HOPS);
  if (ip) outgoing.set("X-Forwarded-For", ip);
}

// Dùng ở nơi không có đối tượng request (Server Component, backendFetch trong Route Handler)
export async function applyClientIpFromRequest(outgoing: Headers): Promise<void> {
  applyClientIp(outgoing, (await headers()).get("x-forwarded-for"));
}
