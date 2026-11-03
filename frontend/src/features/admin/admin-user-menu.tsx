"use client";

import { ExternalLink, LogOut } from "lucide-react";
import Link from "next/link";
import { useRouter } from "next/navigation";
import { Button } from "@/components/ui/button";
import { Skeleton } from "@/components/ui/feedback";
import { useSession } from "@/features/auth/session-context";

// Thanh trên khu quản trị: người đang đăng nhập + vai trò, mở cửa hàng, đăng xuất
export function AdminUserMenu() {
  const { user, isLoading, logout } = useSession();
  const router = useRouter();

  if (isLoading) return <Skeleton className="h-9 w-48" />;
  if (!user) return null;

  return (
    <div className="flex items-center gap-2">
      <div className="hidden text-right sm:block">
        <p className="text-sm font-semibold leading-tight">{user.userName}</p>
        <p className="text-xs text-muted-foreground">{user.roles.join(", ")}</p>
      </div>
      <Button asChild variant="outline" size="sm">
        <Link href="/">
          <ExternalLink /> Cửa hàng
        </Link>
      </Button>
      <Button
        variant="ghost"
        size="sm"
        onClick={async () => {
          await logout();
          router.replace("/login");
          router.refresh();
        }}
      >
        <LogOut /> Đăng xuất
      </Button>
    </div>
  );
}
