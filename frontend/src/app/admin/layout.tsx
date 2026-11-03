import Link from "next/link";
import { redirect } from "next/navigation";
import { Suspense } from "react";
import { Skeleton } from "@/components/ui/feedback";
import { AdminSidebar } from "@/features/admin/admin-sidebar";
import { AdminUserMenu } from "@/features/admin/admin-user-menu";
import { isStaff } from "@/lib/auth/roles";
import { getSessionUser } from "@/lib/server/session";
import { shopName } from "@/lib/shop";

// Cổng vai trò của khu quản trị (server): khách thường → về trang chủ. Đọc cookie nên đặt trong Suspense (Cache Components).
async function StaffGate({ children }: { children: React.ReactNode }) {
  const user = await getSessionUser();
  if (!user) redirect("/login?next=/admin");
  if (!isStaff(user.roles)) redirect("/");
  return <>{children}</>;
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
        <AdminSidebar />
      </aside>
      <div className="flex flex-1 flex-col">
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
