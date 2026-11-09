import "server-only";
import { applyClientIpFromRequest } from "./client-ip";
import { serverEnv } from "./env";
import { getAccessToken } from "./session";

// Gọi backend từ phía server kèm token của phiên (Server Component, Route Handler, Server Action).
// clientIp: false cho dữ liệu công khai đọc trong hàm "use cache" (dùng chung mọi người xem, không được đọc headers()).
export async function backendFetch(
  path: string,
  init: RequestInit & { auth?: boolean; clientIp?: boolean } = {},
): Promise<Response> {
  const { auth = true, clientIp = true, headers, ...rest } = init;
  const outgoing = new Headers(headers);
  outgoing.set("Accept", "application/json");
  // IP người dùng cho giới hạn tần suất của backend (đăng nhập), chỉ khi có proxy tin cậy
  if (clientIp) await applyClientIpFromRequest(outgoing);
  if (auth) {
    const token = await getAccessToken();
    if (token) outgoing.set("Authorization", `Bearer ${token}`);
  }
  return fetch(new URL(path, serverEnv().BACKEND_URL), { ...rest, headers: outgoing, cache: "no-store" });
}
