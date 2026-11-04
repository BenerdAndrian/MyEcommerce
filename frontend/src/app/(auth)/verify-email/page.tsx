import type { Metadata } from "next";
import { Suspense } from "react";
import { Skeleton } from "@/components/ui/feedback";
import { AuthShell } from "@/features/auth/auth-shell";
import { EmailTokenConfirmation } from "@/features/auth/email-token-confirmation";

export const metadata: Metadata = { title: "Xác thực email", robots: { index: false } };

async function WithToken({ searchParams }: { searchParams: Promise<{ token?: string }> }) {
  const { token } = await searchParams;
  return <EmailTokenConfirmation action="verify-email" token={token} />;
}

// Mở từ liên kết trong email: /verify-email?token=…
export default function VerifyEmailPage({ searchParams }: PageProps<"/verify-email">) {
  return (
    <AuthShell eyebrow="Tài khoản" title="Xác thực email">
      <Suspense fallback={<Skeleton className="h-24" />}>
        <WithToken searchParams={searchParams as Promise<{ token?: string }>} />
      </Suspense>
    </AuthShell>
  );
}
