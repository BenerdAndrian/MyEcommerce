import Link from "next/link";
import { redirect } from "next/navigation";
import { Suspense } from "react";
import { Skeleton } from "@/components/ui/feedback";
import { AdminSidebar } from "@/features/admin/admin-sidebar";
import { AccountMenu } from "@/features/auth/account-menu";
import { isStaff } from "@/lib/auth/roles";
import { getSessionUser } from "@/lib/server/session";

// Cổng vai trò của khu quản trị (server): khách thường → về trang chủ. Đọc cookie nên đặt trong Suspense (Cache Components).
async function StaffGate({ children }: { children: React.ReactNode }) {
  const user = await getSessionUser();
  if (!user) redirect("/login?next=/admin");
  if (!isStaff(user.roles)) redirect("/");
  return <>{children}</>;
}

export default function AdminLayout({ children }: LayoutProps<"/admin">) {
  return (
    <div className="flex min-h-full flex-1 flex-col">
      <header className="border-b border-border">
        <div className="flex h-14 items-center justify-between gap-4 px-4">
          <Link href="/admin" className="font-semibold">
            Quản trị cửa hàng
          </Link>
          <AccountMenu />
        </div>
      </header>
      <div className="flex flex-1 flex-col md:flex-row">
        <aside className="border-b border-border p-3 md:w-56 md:border-b-0 md:border-r">
          <AdminSidebar />
        </aside>
        <main className="flex-1 p-4 md:p-6">
          <Suspense fallback={<Skeleton className="h-40 w-full" />}>
            <StaffGate>{children}</StaffGate>
          </Suspense>
        </main>
      </div>
    </div>
  );
}
