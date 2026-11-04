import type { Metadata } from "next";
import { PageHeader } from "@/components/common/data-display";
import { ProductAdminList } from "@/features/catalog-admin/product-admin-list";

export const metadata: Metadata = { title: "Sản phẩm" };

export default function AdminProductsPage() {
  return (
    <div className="space-y-6">
      <PageHeader title="Sản phẩm" description="Mọi sản phẩm, kể cả ngừng bán. Bấm tên để sửa, thêm phiên bản và ảnh." />
      <ProductAdminList />
    </div>
  );
}
