// Chỉ cho chuyển hướng sau đăng nhập tới đường dẫn nội bộ ("/..."), chặn "//evil.com" hay "https://..." (open redirect).
export function safeNextPath(next: string | null | undefined, fallback = "/"): string {
  if (!next || !next.startsWith("/") || next.startsWith("//") || next.startsWith("/\\")) return fallback;
  return next;
}
