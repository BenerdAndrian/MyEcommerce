"use client";

import { Heart, LayoutDashboard, LogOut, ShoppingBag, User } from "lucide-react";
import Link from "next/link";
import { Skeleton } from "@/components/ui/feedback";
import { isStaff } from "@/lib/auth/roles";
import { cn } from "@/lib/cn";
import { useUnseen } from "@/features/layout/unseen-badges";
import { NotificationBell } from "@/features/notifications/notification-list";
import { useSession } from "./session-context";

// Cụm biểu tượng góc phải header: Tài khoản / Yêu thích / Giỏ hàng (+ Quản trị cho nhân viên, Đăng xuất).
// Chưa đăng nhập: "Tài khoản" dẫn tới trang đăng nhập; giỏ / yêu thích vẫn dùng được (lưu trên trình duyệt).
// Số đỏ trên Giỏ hàng / Yêu thích = mục mới thêm chưa xem (unseen-badges), mở trang đó là mất.
function HeaderAction({
  href,
  label,
  icon: Icon,
  onClick,
  count = 0,
}: {
  href?: string;
  label: string;
  icon: React.ComponentType<{ className?: string }>;
  onClick?: () => void;
  // Số mới thêm chưa xem (0 = không hiện)
  count?: number;
}) {
  const className = cn(
    "flex flex-col items-center gap-0.5 whitespace-nowrap rounded-xl px-2 py-1 text-[0.6875rem] font-medium hover:bg-muted",
  );
  const content = (
    <>
      <span className="relative">
        <Icon className="size-5" />
        {count > 0 ? (
          <span className="absolute -right-2.5 -top-2 flex h-4 min-w-4 items-center justify-center rounded-full bg-danger px-1 text-[0.625rem] font-bold leading-none text-danger-foreground">
            {count > 99 ? "99+" : count}
          </span>
        ) : null}
      </span>
      <span className="hidden max-w-20 truncate sm:block">{label}</span>
    </>
  );
  return href ? (
    <Link href={href} className={className} aria-label={count > 0 ? `${label} (${count} mới)` : label}>
      {content}
    </Link>
  ) : (
    <button type="button" onClick={onClick} className={className} aria-label={label}>
      {content}
    </button>
  );
}

export function AccountMenu() {
  const { user, isLoading, signOut } = useSession();
  const newInCart = useUnseen("cart");
  const newInWishlist = useUnseen("wishlist");

  if (isLoading) return <Skeleton className="h-10 w-40" />;

  return (
    <div className="flex items-center gap-1">
      {user && isStaff(user.roles) ? <HeaderAction href="/admin" label="Quản trị" icon={LayoutDashboard} /> : null}
      <HeaderAction href={user ? "/account" : "/login"} label={user ? user.userName : "Tài khoản"} icon={User} />
      {user ? <NotificationBell /> : null}
      <HeaderAction
        href={user ? "/account/wishlist" : "/wishlist"}
        label="Yêu thích"
        icon={Heart}
        count={newInWishlist}
      />
      <HeaderAction href="/cart" label="Giỏ hàng" icon={ShoppingBag} count={newInCart} />
      {user ? (
        <HeaderAction
          label="Đăng xuất"
          icon={LogOut}
          onClick={async () => {
            await signOut("/");
          }}
        />
      ) : null}
    </div>
  );
}
