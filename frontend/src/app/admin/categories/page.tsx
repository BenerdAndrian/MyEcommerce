import type { Metadata } from "next";
import { PageHeader } from "@/components/common/data-display";
import { CategoryManager } from "@/features/catalog-admin/taxonomy-managers";

export const metadata: Metadata = { title: "Danh mục" };

export default function AdminCategoryPage() {
  return (
    <div className="space-y-6">
      <PageHeader title="Danh mục" description="Nhóm sản phẩm hiển thị trên cửa hàng. Danh mục còn sản phẩm thì không xóa được." />
      <CategoryManager />
    </div>
  );
}
