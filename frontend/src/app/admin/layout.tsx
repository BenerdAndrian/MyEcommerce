import Link from "next/link";
import { Suspense } from "react";
import { EmptyState } from "@/components/common/data-display";
import { Button } from "@/components/ui/button";
import { Skeleton } from "@/components/ui/feedback";
import { AdminSidebar } from "@/features/admin/admin-sidebar";
import { AdminUserMenu } from "@/features/admin/admin-user-menu";
import { isStaff } from "@/lib/auth/roles";
import { getSessionUser } from "@/lib/server/session";
import { shopName } from "@/lib/shop";

// Cổng vai trò của khu quản trị (server, trong Suspense vì đọc cookie). Không chuyển hướng giữa lúc render
// (Next coi redirect trong lúc kiểm tra prerender là lỗi): hiện thông báo + lối đi tiếp. Khi người không phải nhân viên
// mở /admin, bản dev của Next cảnh báo "segment was dropped from rendering": đúng ý đồ (trang bị chặn), không phải lỗi.
async function StaffGate({ children }: { children: React.ReactNode }) {
  const user = await getSessionUser();
  if (user && isStaff(user.roles)) return <>{children}</>;
  return (
    <EmptyState
      title={user ? "Bạn không có quyền vào khu quản trị" : "Vui lòng đăng nhập"}
      description={user ? "Khu này dành cho nhân viên cửa hàng." : "Đăng nhập bằng tài khoản nhân viên để tiếp tục."}
      action={
        <Button asChild>
          <Link href={user ? "/" : "/login?next=/admin"}>{user ? "Về cửa hàng" : "Đăng nhập"}</Link>
        </Button>
      }
    />
  );
}

// Khung quản trị: thanh bên tối (thương hiệu + menu), thanh trên sáng (người dùng), nội dung trên nền kem
export default function AdminLayout({ children }: LayoutProps<"/admin">) {
  return (
    <div className="flex min-h-full flex-1 flex-col md:flex-row">
      <aside className="flex flex-col gap-6 bg-ink p-4 text-ink-foreground md:sticky md:top-0 md:h-screen md:w-60 md:p-5">
        <Link href="/admin" className="space-y-1">
          <span className="display block text-2xl">{shopName}</span>
          <span className="eyebrow text-accent">Quản trị</span>
        </Link>
        {/* usePathname ở route động (/admin/users/[id]) là dữ liệu theo request → phải nằm trong Suspense */}
        <Suspense fallback={<Skeleton className="h-10 w-full bg-ink-foreground/10 md:h-64" />}>
          <AdminSidebar />
        </Suspense>
      </aside>
      {/* min-w-0: bảng rộng cuộn trong khung nội dung, không đẩy cả trang tràn ngang */}
      <div className="flex min-w-0 flex-1 flex-col">
        <header className="flex h-16 items-center justify-end border-b border-border bg-card px-4 md:px-8">
          <AdminUserMenu />
        </header>
        <main className="flex-1 p-4 md:p-8">
          <Suspense fallback={<Skeleton className="h-40 w-full" />}>
            <StaffGate>{children}</StaffGate>
          </Suspense>
        </main>
      </div>
    </div>
  );
}
