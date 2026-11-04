import { Suspense } from "react";
import { Skeleton } from "@/components/ui/feedback";
import { AccountSidebar } from "@/features/account/account-sidebar";

// Khung khu tài khoản khách (proxy.ts bắt đăng nhập trước khi vào /account)
export default function AccountLayout({ children }: LayoutProps<"/account">) {
  return (
    <div className="mx-auto grid grid-cols-1 max-w-7xl gap-8 px-4 py-10 lg:grid-cols-[220px_1fr]">
      <aside className="space-y-4 lg:sticky lg:top-32 lg:self-start">
        <p className="eyebrow hidden lg:block">Tài khoản của tôi</p>
        {/* Menu đọc đường dẫn hiện tại (usePathname): ở route động như /account/orders/[id] đó là dữ liệu theo request,
            phải nằm trong Suspense thì Next mới dựng sẵn được phần còn lại của khung */}
        <Suspense fallback={<Skeleton className="h-10 w-full lg:h-64" />}>
          <AccountSidebar />
        </Suspense>
      </aside>
      <div className="min-w-0">{children}</div>
    </div>
  );
}
