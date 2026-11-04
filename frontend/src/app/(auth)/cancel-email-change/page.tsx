import type { Metadata } from "next";
import { Suspense } from "react";
import { Skeleton } from "@/components/ui/feedback";
import { AuthShell } from "@/features/auth/auth-shell";
import { EmailTokenConfirmation } from "@/features/auth/email-token-confirmation";

export const metadata: Metadata = { title: "Hủy đổi email", robots: { index: false } };

async function WithToken({ searchParams }: { searchParams: Promise<{ token?: string }> }) {
  const { token } = await searchParams;
  return <EmailTokenConfirmation action="cancel-email-change" token={token} />;
}

// Mở từ liên kết trong email: /cancel-email-change?token=…
export default function CancelEmailChangePage({ searchParams }: PageProps<"/cancel-email-change">) {
  return (
    <AuthShell eyebrow="Tài khoản" title="Hủy đổi email">
      <Suspense fallback={<Skeleton className="h-24" />}>
        <WithToken searchParams={searchParams as Promise<{ token?: string }>} />
      </Suspense>
    </AuthShell>
  );
}
