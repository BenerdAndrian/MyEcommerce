import type { Metadata } from "next";
import { PageHeader } from "@/components/common/data-display";
import { TransferList } from "@/features/inventory/transfer-list";

export const metadata: Metadata = { title: "Điều chuyển kho" };

export default function TransfersPage() {
  return (
    <div className="space-y-6">
      <PageHeader
        title="Điều chuyển kho"
        description="Chuyển hàng giữa các kho: quản trị viên duyệt (giữ hàng ở kho đi), kho đi xuất, kho đến nhận theo số thực tế."
      />
      <TransferList />
    </div>
  );
}
