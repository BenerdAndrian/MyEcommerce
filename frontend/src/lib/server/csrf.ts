import "server-only";
import { serverEnv } from "./env";

const SAFE_METHODS = new Set(["GET", "HEAD", "OPTIONS"]);

// ⚙️ Chống CSRF: request ghi (POST/PUT/PATCH/DELETE) phải đến từ chính trang này.
// Trình duyệt luôn gửi header Origin cho request ghi; thiếu hoặc khác APP_ORIGIN → từ chối.
export function isTrustedWrite(request: Request): boolean {
  if (SAFE_METHODS.has(request.method)) return true;
  const origin = request.headers.get("origin");
  return origin !== null && origin === new URL(serverEnv().APP_ORIGIN).origin;
}
