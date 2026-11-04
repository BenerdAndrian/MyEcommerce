import type { Metadata } from "next";
import { notFound } from "next/navigation";
import { Suspense } from "react";
import { PageHeader } from "@/components/common/data-display";
import { Skeleton } from "@/components/ui/feedback";
import { InvoiceDetail } from "@/features/invoices-admin/invoice-detail";

export const metadata: Metadata = { title: "Hóa đơn điện tử" };

async function Content({ params }: { params: Promise<{ id: string }> }) {
  const id = Number((await params).id);
  if (!Number.isSafeInteger(id) || id < 1) notFound();
  return <InvoiceDetail id={id} />;
}

export default function InvoiceDetailPage({ params }: { params: Promise<{ id: string }> }) {
  return (
    <div className="space-y-6">
      <PageHeader title="Hóa đơn điện tử" />
      <Suspense fallback={<Skeleton className="h-96" />}>
        <Content params={params} />
      </Suspense>
    </div>
  );
}
