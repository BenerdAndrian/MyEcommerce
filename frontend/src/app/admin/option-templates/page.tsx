import type { Metadata } from "next";
import { PageHeader } from "@/components/common/data-display";
import { OptionTemplateManager } from "@/features/catalog-admin/spec-managers";

export const metadata: Metadata = { title: "Mẫu tùy chọn" };

export default function AdminOptionTemplatePage() {
  return (
    <div className="space-y-6">
      <PageHeader title="Mẫu tùy chọn" description="Bộ giá trị dùng lại (Size, Màu…), gắn vào danh mục để gợi ý khi tạo option." />
      <OptionTemplateManager />
    </div>
  );
}
