import type { Metadata } from "next";
import { notFound } from "next/navigation";
import { AdminOrderDetailView } from "@/features/orders-admin/admin-order-detail";

export const metadata: Metadata = { title: "Chi tiết đơn" };

async function Detail({ params }: { params: Promise<{ id: string }> }) {
  const id = Number((await params).id);
  if (!Number.isInteger(id) || id <= 0) notFound();
  return <AdminOrderDetailView orderId={id} />;
}

// Khung quản trị đã bọc nội dung trong Suspense (StaffGate)
export default function AdminOrderDetailPage({ params }: PageProps<"/admin/orders/[id]">) {
  return <Detail params={params} />;
}
