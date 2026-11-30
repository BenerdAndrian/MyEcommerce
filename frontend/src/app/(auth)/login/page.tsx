import type { Metadata } from "next";
import { Suspense } from "react";
import { DemoAccounts } from "@/components/common/demo-accounts";
import { AuthShell } from "@/features/auth/auth-shell";
import { loginNotice } from "@/features/account/account-deletion-notice";
import { LoginForm } from "@/features/auth/login-form";

export const metadata: Metadata = { title: "Đăng nhập" };

type LoginSearch = { next?: string; notice?: string; until?: string };

// searchParams là dữ liệu lúc request → đọc trong Suspense, khung trang vẫn prerender được
async function LoginFormWithNext({ searchParams }: { searchParams: Promise<LoginSearch> }) {
  const { next, notice, until } = await searchParams;
  return <LoginForm next={next} pageNotice={loginNotice(notice, until)} />;
}

export default function LoginPage({ searchParams }: PageProps<"/login">) {
  return (
    <AuthShell eyebrow="Chào mừng trở lại" title="Đăng nhập" description="Đăng nhập để mua hàng, theo dõi đơn và đổi trả.">
      <DemoAccounts />
      <Suspense fallback={<LoginForm />}>
        <LoginFormWithNext searchParams={searchParams as Promise<LoginSearch>} />
      </Suspense>
    </AuthShell>
  );
}
