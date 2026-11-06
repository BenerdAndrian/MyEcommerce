import type { Metadata } from "next";
import { notFound } from "next/navigation";
import { Suspense } from "react";
import { PageHeader } from "@/components/common/data-display";
import { Skeleton } from "@/components/ui/feedback";
import { StockDetail } from "@/features/inventory/stock-detail";

export const metadata: Metadata = { title: "Chi tiết tồn kho" };

async function Content({ params }: { params: Promise<{ stockId: string }> }) {
  const stockId = Number((await params).stockId);
  if (!Number.isSafeInteger(stockId) || stockId < 1) notFound();
  return <StockDetail stockId={stockId} />;
}

export default function StockDetailPage({ params }: { params: Promise<{ stockId: string }> }) {
  return (
    <div className="space-y-6">
      <PageHeader title="Chi tiết tồn kho" />
      <Suspense fallback={<Skeleton className="h-96" />}>
        <Content params={params} />
      </Suspense>
    </div>
  );
}
