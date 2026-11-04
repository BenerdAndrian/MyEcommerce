import type { Metadata } from "next";
import { notFound } from "next/navigation";
import { AdminAfterSaleDetailView } from "@/features/after-sales-admin/admin-after-sale-detail";

export const metadata: Metadata = { title: "Chi tiết đổi / trả" };

async function Detail({ params }: { params: Promise<{ id: string }> }) {
  const id = Number((await params).id);
  if (!Number.isInteger(id) || id <= 0) notFound();
  return <AdminAfterSaleDetailView id={id} />;
}

// Khung quản trị đã bọc nội dung trong Suspense (StaffGate)
export default function AdminAfterSaleDetailPage({ params }: PageProps<"/admin/after-sales/[id]">) {
  return <Detail params={params} />;
}
