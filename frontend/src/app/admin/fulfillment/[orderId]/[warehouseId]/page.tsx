import { Suspense } from "react";
import { Skeleton } from "@/components/ui/feedback";
import type { Metadata } from "next";
import { notFound } from "next/navigation";
import { PackingView } from "@/features/fulfillment/packing-view";

export const metadata: Metadata = { title: "Đóng gói đơn" };

async function Detail({ params }: { params: Promise<{ orderId: string; warehouseId: string }> }) {
  const { orderId, warehouseId } = await params;
  const order = Number(orderId);
  const warehouse = Number(warehouseId);
  if (!Number.isInteger(order) || order <= 0 || !Number.isInteger(warehouse) || warehouse <= 0) notFound();
  return <PackingView orderId={order} warehouseId={warehouse} />;
}

// Đọc params phải nằm trong Suspense của chính trang (Next chặn khi chuyển trang tức thì nếu không có)
export default function AdminPackingPage({ params }: PageProps<"/admin/fulfillment/[orderId]/[warehouseId]">) {
  return (
    <Suspense fallback={<Skeleton className="h-96" />}>
      <Detail params={params} />
    </Suspense>
  );
}
