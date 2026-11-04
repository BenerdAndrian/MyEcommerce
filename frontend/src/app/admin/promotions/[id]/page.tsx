import type { Metadata } from "next";
import { notFound } from "next/navigation";
import { Suspense } from "react";
import { Skeleton } from "@/components/ui/feedback";
import { PromotionEditorPage } from "@/features/promotions-admin/promotion-editor";

export const metadata: Metadata = { title: "Sửa khuyến mãi" };

async function Detail({ params }: { params: Promise<{ id: string }> }) {
  const id = Number((await params).id);
  if (!Number.isInteger(id) || id <= 0) notFound();
  return <PromotionEditorPage id={id} />;
}

// Đọc params phải nằm trong Suspense của chính trang (Next chặn khi chuyển trang tức thì nếu không có)
export default function PromotionDetailPage({ params }: PageProps<"/admin/promotions/[id]">) {
  return (
    <Suspense fallback={<Skeleton className="h-96" />}>
      <Detail params={params} />
    </Suspense>
  );
}
