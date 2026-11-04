import type { Metadata } from "next";
import { notFound } from "next/navigation";
import { Suspense } from "react";
import { Skeleton } from "@/components/ui/feedback";
import { AfterSaleDetailView } from "@/features/after-sales/after-sale-detail";

export const metadata: Metadata = { title: "Yêu cầu đổi / trả" };

async function Detail({ params }: { params: Promise<{ id: string }> }) {
  const id = Number((await params).id);
  if (!Number.isInteger(id) || id <= 0) notFound();
  return <AfterSaleDetailView id={id} />;
}

export default function ReturnDetailPage({ params }: PageProps<"/account/returns/[id]">) {
  return (
    <Suspense fallback={<Skeleton className="h-96" />}>
      <Detail params={params} />
    </Suspense>
  );
}
