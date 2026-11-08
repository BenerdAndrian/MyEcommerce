// Tên cookie phiên: một chỗ, dùng chung cho proxy.ts (chặn trang cần đăng nhập) và lib/server/session.ts (đọc / ghi).
export const SESSION_COOKIE = "shop_session";
// Refresh token (gia hạn phiên): cookie httpOnly riêng, sống lâu hơn access token
export const REFRESH_COOKIE = "shop_refresh";
