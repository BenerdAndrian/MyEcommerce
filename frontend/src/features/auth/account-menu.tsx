"use client";

import Link from "next/link";
import { useRouter } from "next/navigation";
import { Button } from "@/components/ui/button";
import { Skeleton } from "@/components/ui/feedback";
import { isStaff } from "@/lib/auth/roles";
import { useSession } from "./session-context";

// Góc phải header: chưa đăng nhập → nút Đăng nhập; đã đăng nhập → tên + (Quản trị nếu là nhân viên) + Đăng xuất
export function AccountMenu() {
  const { user, isLoading, logout } = useSession();
  const router = useRouter();

  if (isLoading) return <Skeleton className="h-8 w-24" />;
  if (!user) {
    return (
      <Button asChild size="sm">
        <Link href="/login">Đăng nhập</Link>
      </Button>
    );
  }
  return (
    <div className="flex items-center gap-2">
      <span className="hidden text-sm text-muted-foreground sm:inline">Xin chào, {user.userName}</span>
      {isStaff(user.roles) ? (
        <Button asChild variant="outline" size="sm">
          <Link href="/admin">Quản trị</Link>
        </Button>
      ) : null}
      <Button
        variant="ghost"
        size="sm"
        onClick={async () => {
          await logout();
          router.replace("/");
          router.refresh();
        }}
      >
        Đăng xuất
      </Button>
    </div>
  );
}
