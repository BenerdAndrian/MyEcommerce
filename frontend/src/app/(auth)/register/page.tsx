import type { Metadata } from "next";
import { Suspense } from "react";
import { AuthShell } from "@/features/auth/auth-shell";
import { RegisterForm } from "@/features/auth/register-form";

export const metadata: Metadata = { title: "Đăng ký" };

async function RegisterFormWithNext({ searchParams }: { searchParams: Promise<{ next?: string }> }) {
  const { next } = await searchParams;
  return <RegisterForm next={next} />;
}

export default function RegisterPage({ searchParams }: PageProps<"/register">) {
  return (
    <AuthShell eyebrow="Thành viên mới" title="Đăng ký" description="Tạo tài khoản để mua hàng, theo dõi đơn và đổi trả.">
      <Suspense fallback={<RegisterForm />}>
        <RegisterFormWithNext searchParams={searchParams as Promise<{ next?: string }>} />
      </Suspense>
    </AuthShell>
  );
}
