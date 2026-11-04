import type { Metadata } from "next";
import { notFound } from "next/navigation";
import { ProductAdminDetail } from "@/features/catalog-admin/product-admin-detail";

export const metadata: Metadata = { title: "Sửa sản phẩm" };

async function Detail({ params }: { params: Promise<{ id: string }> }) {
  const id = Number((await params).id);
  if (!Number.isInteger(id) || id <= 0) notFound();
  return <ProductAdminDetail productId={id} />;
}

// Khung quản trị đã bọc nội dung trong Suspense (StaffGate)
export default function AdminProductDetailPage({ params }: PageProps<"/admin/products/[id]">) {
  return <Detail params={params} />;
}
