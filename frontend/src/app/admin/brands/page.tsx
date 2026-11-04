import type { Metadata } from "next";
import { PageHeader } from "@/components/common/data-display";
import { BrandManager } from "@/features/catalog-admin/taxonomy-managers";

export const metadata: Metadata = { title: "Thương hiệu" };

export default function AdminBrandPage() {
  return (
    <div className="space-y-6">
      <PageHeader title="Thương hiệu" description="Thương hiệu gắn với sản phẩm. Thương hiệu còn sản phẩm thì không xóa được." />
      <BrandManager />
    </div>
  );
}
