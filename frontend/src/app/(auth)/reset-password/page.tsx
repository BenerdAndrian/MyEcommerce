import type { Metadata } from "next";
import { Suspense } from "react";
import { Skeleton } from "@/components/ui/feedback";
import { AuthShell } from "@/features/auth/auth-shell";
import { ResetPasswordForm } from "@/features/auth/reset-password-form";

export const metadata: Metadata = { title: "Đặt lại mật khẩu", robots: { index: false } };

async function ResetWithToken({ searchParams }: { searchParams: Promise<{ token?: string }> }) {
  const { token } = await searchParams;
  return <ResetPasswordForm token={token} />;
}

// Mở từ liên kết trong email: /reset-password?token=…
export default function ResetPasswordPage({ searchParams }: PageProps<"/reset-password">) {
  return (
    <AuthShell eyebrow="Lấy lại tài khoản" title="Mật khẩu mới">
      <Suspense fallback={<Skeleton className="h-48" />}>
        <ResetWithToken searchParams={searchParams as Promise<{ token?: string }>} />
      </Suspense>
    </AuthShell>
  );
}
