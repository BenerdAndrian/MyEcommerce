import type { Metadata } from "next";
import { PageHeader } from "@/components/common/data-display";
import { AttributeManager } from "@/features/catalog-admin/spec-managers";

export const metadata: Metadata = { title: "Thông số kỹ thuật" };

export default function AdminAttributePage() {
  return (
    <div className="space-y-6">
      <PageHeader title="Thông số kỹ thuật" description="Thư viện thông số dùng cho mọi danh mục (màn hình, pin, chất liệu…)." />
      <AttributeManager />
    </div>
  );
}
