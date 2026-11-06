import {
  ArrowLeftRight,
  PackagePlus,
  TriangleAlert,
  ClipboardCheck,
  BadgeCheck,
  FileText,
  Coins,
  Settings,
  Flag,
  MessageSquare,
  MessagesSquare,
  Award,
  Ban,
  BadgePercent,
  CreditCard,
  Crown,
  HandCoins,
  Megaphone,
  RotateCcw,
  Boxes,
  FolderTree,
  Gift,
  PackageCheck,
  ShoppingBag,
  Truck,
  Warehouse,
  LayoutDashboard,
  ListChecks,
  Package,
  SlidersHorizontal,
  Tags,
  Users,
  type LucideIcon,
} from "lucide-react";

// Menu khu quản trị khai báo MỘT chỗ: thêm màn hình = thêm một dòng (đường dẫn, nhãn, biểu tượng, vai trò được thấy).
// Vai trò chỉ để ẩn / hiện menu; backend vẫn kiểm quyền từng API.
export type AdminNavItem = {
  href: string;
  label: string;
  icon: LucideIcon;
  roles: string[];
};

export const ADMIN_NAV: AdminNavItem[] = [
  { href: "/admin", label: "Tổng quan", icon: LayoutDashboard, roles: ["Admin", "Warehouse", "Accountant"] },
  { href: "/admin/orders", label: "Đơn hàng", icon: ShoppingBag, roles: ["Admin"] },
  { href: "/admin/cancel-requests", label: "Yêu cầu hủy", icon: Ban, roles: ["Admin"] },
  { href: "/admin/after-sales", label: "Đổi / trả", icon: RotateCcw, roles: ["Admin", "Warehouse"] },
  { href: "/admin/refunds", label: "Hoàn tiền", icon: HandCoins, roles: ["Admin"] },
  { href: "/admin/invoices", label: "Hóa đơn điện tử", icon: FileText, roles: ["Admin", "Accountant"] },
  { href: "/admin/invoices/issuer", label: "Hồ sơ người bán", icon: BadgeCheck, roles: ["Admin", "Accountant"] },
  { href: "/admin/payments", label: "Đối soát thanh toán", icon: CreditCard, roles: ["Admin"] },
  { href: "/admin/payments/cod", label: "Thu hộ (COD)", icon: CreditCard, roles: ["Admin"] },
  { href: "/admin/fulfillment", label: "Đóng gói", icon: PackageCheck, roles: ["Admin", "Warehouse"] },
  { href: "/admin/warehouses", label: "Kho", icon: Warehouse, roles: ["Admin"] },
  { href: "/admin/inventory", label: "Tồn kho", icon: Boxes, roles: ["Admin", "Warehouse"] },
  { href: "/admin/transfers", label: "Điều chuyển kho", icon: ArrowLeftRight, roles: ["Admin", "Warehouse"] },
  { href: "/admin/stocktakes", label: "Kiểm kê", icon: ClipboardCheck, roles: ["Admin", "Warehouse"] },
  { href: "/admin/low-stock", label: "Hàng sắp hết", icon: TriangleAlert, roles: ["Admin", "Warehouse"] },
  { href: "/admin/replenishment", label: "Bổ sung hàng", icon: PackagePlus, roles: ["Admin", "Warehouse"] },
  { href: "/admin/shipping", label: "Giao hàng", icon: Truck, roles: ["Admin"] },
  { href: "/admin/promotions", label: "Khuyến mãi", icon: BadgePercent, roles: ["Admin"] },
  { href: "/admin/campaigns", label: "Chiến dịch", icon: Megaphone, roles: ["Admin"] },
  { href: "/admin/ranks", label: "Hạng thành viên", icon: Crown, roles: ["Admin"] },
  { href: "/admin/products", label: "Sản phẩm", icon: Package, roles: ["Admin"] },
  { href: "/admin/categories", label: "Danh mục", icon: FolderTree, roles: ["Admin"] },
  { href: "/admin/brands", label: "Thương hiệu", icon: Award, roles: ["Admin"] },
  { href: "/admin/tags", label: "Tag", icon: Tags, roles: ["Admin"] },
  { href: "/admin/addons", label: "Dịch vụ kèm theo", icon: Gift, roles: ["Admin"] },
  { href: "/admin/attributes", label: "Thông số", icon: ListChecks, roles: ["Admin"] },
  { href: "/admin/option-templates", label: "Mẫu tùy chọn", icon: SlidersHorizontal, roles: ["Admin"] },
  { href: "/admin/chat", label: "Chat với khách", icon: MessagesSquare, roles: ["Admin", "Warehouse", "Accountant"] },
  { href: "/admin/comments", label: "Kiểm duyệt bình luận", icon: MessageSquare, roles: ["Admin"] },
  { href: "/admin/reports", label: "Báo cáo vi phạm", icon: Flag, roles: ["Admin"] },
  { href: "/admin/report-reasons", label: "Lý do báo cáo", icon: ListChecks, roles: ["Admin"] },
  { href: "/admin/exchange-rates", label: "Tỷ giá", icon: Coins, roles: ["Admin"] },
  { href: "/admin/settings", label: "Cài đặt kinh doanh", icon: Settings, roles: ["Admin"] },
  { href: "/admin/users", label: "Người dùng", icon: Users, roles: ["Admin"] },
];

export function visibleNav(roles: readonly string[]): AdminNavItem[] {
  return ADMIN_NAV.filter((item) => item.roles.some((role) => roles.includes(role)));
}

// Mục đang mở = mục khớp đường dẫn dài nhất (vd. /admin/invoices/issuer chỉ sáng "Hồ sơ người bán", không sáng cả
// "Hóa đơn điện tử"); /admin chỉ khớp đúng trang tổng quan.
export function activeNavHref(pathname: string, items: readonly AdminNavItem[]): string | null {
  const matches = items
    .map((item) => item.href)
    .filter((href) => (href === "/admin" ? pathname === href : pathname === href || pathname.startsWith(`${href}/`)));
  return matches.sort((a, b) => b.length - a.length)[0] ?? null;
}
