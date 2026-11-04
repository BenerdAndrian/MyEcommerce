import type { Metadata } from "next";
import { PageHeader } from "@/components/common/data-display";
import { TagManager } from "@/features/catalog-admin/taxonomy-managers";

export const metadata: Metadata = { title: "Tag" };

export default function AdminTagPage() {
  return (
    <div className="space-y-6">
      <PageHeader title="Tag" description="Nhãn gắn lên sản phẩm (mới, giảm giá…). Tag tắt thì khách không thấy." />
      <TagManager />
    </div>
  );
}
