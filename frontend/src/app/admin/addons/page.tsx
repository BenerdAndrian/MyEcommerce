import type { Metadata } from "next";
import { PageHeader } from "@/components/common/data-display";
import { AddOnManager } from "@/features/catalog-admin/addon-manager";

export const metadata: Metadata = { title: "Dịch vụ kèm theo" };

export default function AdminAddOnsPage() {
  return (
    <div className="space-y-6">
      <PageHeader
        title="Dịch vụ kèm theo"
        description="Gói quà, khắc tên… khách chọn thêm ở giỏ hàng. Gắn cho một sản phẩm hoặc dùng chung cho cả danh mục."
      />
      <AddOnManager />
    </div>
  );
}
