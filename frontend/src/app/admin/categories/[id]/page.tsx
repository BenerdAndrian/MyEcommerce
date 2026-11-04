import { Suspense } from "react";
import { Skeleton } from "@/components/ui/feedback";
import type { Metadata } from "next";
import { notFound } from "next/navigation";
import { CategoryTemplatesEditor } from "@/features/catalog-admin/category-templates-editor";

export const metadata: Metadata = { title: "Mẫu của danh mục" };

async function Detail({ params }: { params: Promise<{ id: string }> }) {
  const id = Number((await params).id);
  if (!Number.isInteger(id) || id <= 0) notFound();
  return <CategoryTemplatesEditor categoryId={id} />;
}

// Đọc params phải nằm trong Suspense của chính trang (Next chặn khi chuyển trang tức thì nếu không có)
export default function AdminCategoryTemplatesPage({ params }: PageProps<"/admin/categories/[id]">) {
  return (
    <Suspense fallback={<Skeleton className="h-96" />}>
      <Detail params={params} />
    </Suspense>
  );
}
