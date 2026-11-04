import type { Metadata } from "next";
import { Suspense } from "react";
import { AuthShell } from "@/features/auth/auth-shell";
import { LoginForm } from "@/features/auth/login-form";

export const metadata: Metadata = { title: "Đăng nhập" };

// searchParams là dữ liệu lúc request → đọc trong Suspense, khung trang vẫn prerender được
async function LoginFormWithNext({ searchParams }: { searchParams: Promise<{ next?: string }> }) {
  const { next } = await searchParams;
  return <LoginForm next={next} />;
}

export default function LoginPage({ searchParams }: PageProps<"/login">) {
  return (
    <AuthShell eyebrow="Chào mừng trở lại" title="Đăng nhập" description="Đăng nhập để mua hàng, theo dõi đơn và đổi trả.">
      <Suspense fallback={<LoginForm />}>
        <LoginFormWithNext searchParams={searchParams as Promise<{ next?: string }>} />
      </Suspense>
    </AuthShell>
  );
}
