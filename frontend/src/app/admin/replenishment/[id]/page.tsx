import type { Metadata } from "next";
import { notFound } from "next/navigation";
import { Suspense } from "react";
import { PageHeader } from "@/components/common/data-display";
import { Skeleton } from "@/components/ui/feedback";
import { ReplenishmentDetail } from "@/features/inventory/replenishment-detail";

export const metadata: Metadata = { title: "Yêu cầu bổ sung hàng" };

async function Content({ params }: { params: Promise<{ id: string }> }) {
  const id = Number((await params).id);
  if (!Number.isSafeInteger(id) || id < 1) notFound();
  return <ReplenishmentDetail id={id} />;
}

export default function ReplenishmentDetailPage({ params }: { params: Promise<{ id: string }> }) {
  return (
    <div className="space-y-6">
      <PageHeader title="Yêu cầu bổ sung hàng" />
      <Suspense fallback={<Skeleton className="h-96" />}>
        <Content params={params} />
      </Suspense>
    </div>
  );
}
