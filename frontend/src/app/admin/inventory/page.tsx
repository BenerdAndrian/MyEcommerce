import type { Metadata } from "next";
import { PageHeader } from "@/components/common/data-display";
import { InventoryView } from "@/features/inventory/inventory-view";

export const metadata: Metadata = { title: "Tồn kho" };

export default function AdminInventoryPage() {
  return (
    <div className="space-y-6">
      <PageHeader
        title="Tồn kho"
        description="Tồn theo từng kho. Quản trị viên nhập hàng tay theo mã và điều chỉnh có lý do (mọi thay đổi được ghi lại)."
      />
      <InventoryView />
    </div>
  );
}
