// Đọc claim của JWT backend CHỈ để quyết định giao diện (hiện menu admin, chào người dùng).
// Không kiểm chữ ký ở đây: mọi lời gọi API đều được backend kiểm quyền lại.

export type SessionUser = {
  id: number;
  userName: string;
  email: string;
  roles: string[];
  expiresAt: number; // epoch ms
};

const CLAIM_ID = "http://schemas.xmlsoap.org/ws/2005/05/identity/claims/nameidentifier";
const CLAIM_NAME = "http://schemas.xmlsoap.org/ws/2005/05/identity/claims/name";
const CLAIM_EMAIL = "http://schemas.xmlsoap.org/ws/2005/05/identity/claims/emailaddress";
const CLAIM_ROLE = "http://schemas.microsoft.com/ws/2008/06/identity/claims/role";

function decodeSegment(segment: string): unknown {
  const base64 = segment.replace(/-/g, "+").replace(/_/g, "/");
  const padded = base64 + "=".repeat((4 - (base64.length % 4)) % 4);
  return JSON.parse(new TextDecoder().decode(Uint8Array.from(atob(padded), (c) => c.charCodeAt(0))));
}

export function readToken(token: string, now = Date.now()): SessionUser | null {
  const parts = token.split(".");
  if (parts.length !== 3) return null;
  try {
    const claims = decodeSegment(parts[1]) as Record<string, unknown>;
    const expiresAt = typeof claims.exp === "number" ? claims.exp * 1000 : 0;
    if (expiresAt <= now) return null;
    const role = claims[CLAIM_ROLE] ?? claims.role;
    return {
      id: Number(claims[CLAIM_ID] ?? claims.sub),
      userName: String(claims[CLAIM_NAME] ?? claims.unique_name ?? ""),
      email: String(claims[CLAIM_EMAIL] ?? claims.email ?? ""),
      roles: Array.isArray(role) ? role.map(String) : role ? [String(role)] : [],
      expiresAt,
    };
  } catch {
    return null;
  }
}
