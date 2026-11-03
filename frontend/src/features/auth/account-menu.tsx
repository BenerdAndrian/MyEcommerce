"use client";

import { Heart, LayoutDashboard, LogOut, ShoppingBag, User } from "lucide-react";
import Link from "next/link";
import { useRouter } from "next/navigation";
import { Skeleton } from "@/components/ui/feedback";
import { isStaff } from "@/lib/auth/roles";
import { cn } from "@/lib/cn";
import { useSession } from "./session-context";

// Cụm biểu tượng góc phải header: Tài khoản / Yêu thích / Giỏ hàng (+ Quản trị cho nhân viên, Đăng xuất).
// Chưa đăng nhập: "Tài khoản" dẫn tới trang đăng nhập.
function HeaderAction({
  href,
  label,
  icon: Icon,
  onClick,
}: {
  href?: string;
  label: string;
  icon: React.ComponentType<{ className?: string }>;
  onClick?: () => void;
}) {
  const className = cn(
    "flex flex-col items-center gap-0.5 whitespace-nowrap rounded-xl px-2 py-1 text-[0.6875rem] font-medium hover:bg-muted",
  );
  const content = (
    <>
      <Icon className="size-5" />
      <span className="hidden max-w-20 truncate sm:block">{label}</span>
    </>
  );
  return href ? (
    <Link href={href} className={className} aria-label={label}>
      {content}
    </Link>
  ) : (
    <button type="button" onClick={onClick} className={className} aria-label={label}>
      {content}
    </button>
  );
}

export function AccountMenu() {
  const { user, isLoading, logout } = useSession();
  const router = useRouter();

  if (isLoading) return <Skeleton className="h-10 w-40" />;

  return (
    <div className="flex items-center gap-1">
      {user && isStaff(user.roles) ? <HeaderAction href="/admin" label="Quản trị" icon={LayoutDashboard} /> : null}
      <HeaderAction href={user ? "/account" : "/login"} label={user ? user.userName : "Tài khoản"} icon={User} />
      <HeaderAction href="/account/wishlist" label="Yêu thích" icon={Heart} />
      <HeaderAction href="/cart" label="Giỏ hàng" icon={ShoppingBag} />
      {user ? (
        <HeaderAction
          label="Đăng xuất"
          icon={LogOut}
          onClick={async () => {
            await logout();
            router.replace("/");
            router.refresh();
          }}
        />
      ) : null}
    </div>
  );
}
