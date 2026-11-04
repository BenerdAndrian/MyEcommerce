import { Suspense } from "react";
import { Skeleton } from "@/components/ui/feedback";
import type { Metadata } from "next";
import { notFound } from "next/navigation";
import { AdminAfterSaleDetailView } from "@/features/after-sales-admin/admin-after-sale-detail";

export const metadata: Metadata = { title: "Chi tiết đổi / trả" };

async function Detail({ params }: { params: Promise<{ id: string }> }) {
  const id = Number((await params).id);
  if (!Number.isInteger(id) || id <= 0) notFound();
  return <AdminAfterSaleDetailView id={id} />;
}

// Đọc params phải nằm trong Suspense của chính trang (Next chặn khi chuyển trang tức thì nếu không có)
export default function AdminAfterSaleDetailPage({ params }: PageProps<"/admin/after-sales/[id]">) {
  return (
    <Suspense fallback={<Skeleton className="h-96" />}>
      <Detail params={params} />
    </Suspense>
  );
}
