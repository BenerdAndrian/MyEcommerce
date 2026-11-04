import type { Metadata } from "next";
import { notFound } from "next/navigation";
import { Suspense } from "react";
import { Skeleton } from "@/components/ui/feedback";
import { AfterSaleRequestForm } from "@/features/after-sales/after-sale-request-form";

export const metadata: Metadata = { title: "Yêu cầu đổi / trả" };

// /account/orders/{id}/after-sale?item={orderItemId}
async function Form({ params, searchParams }: { params: Promise<{ id: string }>; searchParams: Promise<{ item?: string }> }) {
  const orderId = Number((await params).id);
  const item = Number((await searchParams).item);
  if (!Number.isInteger(orderId) || orderId <= 0 || !Number.isInteger(item) || item <= 0) notFound();
  return <AfterSaleRequestForm orderId={orderId} orderItemId={item} />;
}

export default function NewAfterSalePage({ params, searchParams }: PageProps<"/account/orders/[id]/after-sale">) {
  return (
    <Suspense fallback={<Skeleton className="h-96" />}>
      <Form params={params} searchParams={searchParams as Promise<{ item?: string }>} />
    </Suspense>
  );
}
