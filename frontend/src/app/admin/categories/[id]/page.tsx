import type { Metadata } from "next";
import { notFound } from "next/navigation";
import { CategoryTemplatesEditor } from "@/features/catalog-admin/category-templates-editor";

export const metadata: Metadata = { title: "Mẫu của danh mục" };

async function Detail({ params }: { params: Promise<{ id: string }> }) {
  const id = Number((await params).id);
  if (!Number.isInteger(id) || id <= 0) notFound();
  return <CategoryTemplatesEditor categoryId={id} />;
}

// Khung quản trị đã bọc nội dung trong Suspense (StaffGate)
export default function AdminCategoryTemplatesPage({ params }: PageProps<"/admin/categories/[id]">) {
  return <Detail params={params} />;
}
