import type { Metadata } from "next";
import { notFound } from "next/navigation";
import { Suspense } from "react";
import { PageHeader } from "@/components/common/data-display";
import { Skeleton } from "@/components/ui/feedback";
import { TransferDetail } from "@/features/inventory/transfer-detail";

export const metadata: Metadata = { title: "Phiếu điều chuyển" };

async function Content({ params }: { params: Promise<{ id: string }> }) {
  const id = Number((await params).id);
  if (!Number.isSafeInteger(id) || id < 1) notFound();
  return <TransferDetail id={id} />;
}

export default function TransferDetailPage({ params }: { params: Promise<{ id: string }> }) {
  return (
    <div className="space-y-6">
      <PageHeader title="Phiếu điều chuyển" />
      <Suspense fallback={<Skeleton className="h-96" />}>
        <Content params={params} />
      </Suspense>
    </div>
  );
}
