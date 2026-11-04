import { Flag, Bell, Crown, MessagesSquare, Heart, LayoutDashboard, MapPin, Package, RotateCcw, ShieldCheck, Ticket, UserRound, type LucideIcon } from "lucide-react";

// Menu khu tài khoản khách, khai báo một chỗ: thêm trang = thêm một dòng
export type AccountNavItem = { href: string; label: string; icon: LucideIcon };

export const ACCOUNT_NAV: AccountNavItem[] = [
  { href: "/account", label: "Tổng quan", icon: LayoutDashboard },
  { href: "/account/orders", label: "Đơn hàng", icon: Package },
  { href: "/account/returns", label: "Đổi / trả", icon: RotateCcw },
  { href: "/account/wishlist", label: "Yêu thích", icon: Heart },
  { href: "/account/vouchers", label: "Ví voucher", icon: Ticket },
  { href: "/account/loyalty", label: "Thành viên", icon: Crown },
  { href: "/account/addresses", label: "Sổ địa chỉ", icon: MapPin },
  { href: "/account/notifications", label: "Thông báo", icon: Bell },
  { href: "/account/chat", label: "Chat với shop", icon: MessagesSquare },
  { href: "/account/reports", label: "Báo cáo của tôi", icon: Flag },
  { href: "/account/profile", label: "Hồ sơ", icon: UserRound },
  { href: "/account/security", label: "Bảo mật", icon: ShieldCheck },
];
