import type { Metadata } from "next";
import { Suspense } from "react";
import { Skeleton } from "@/components/ui/feedback";
import { AuthShell } from "@/features/auth/auth-shell";
import { EmailTokenConfirmation } from "@/features/auth/email-token-confirmation";

export const metadata: Metadata = { title: "Xác nhận email mới", robots: { index: false } };

async function WithToken({ searchParams }: { searchParams: Promise<{ token?: string }> }) {
  const { token } = await searchParams;
  return <EmailTokenConfirmation action="confirm-email-change" token={token} />;
}

// Mở từ liên kết trong email: /confirm-email-change?token=…
export default function ConfirmEmailChangePage({ searchParams }: PageProps<"/confirm-email-change">) {
  return (
    <AuthShell eyebrow="Tài khoản" title="Xác nhận email mới">
      <Suspense fallback={<Skeleton className="h-24" />}>
        <WithToken searchParams={searchParams as Promise<{ token?: string }>} />
      </Suspense>
    </AuthShell>
  );
}
