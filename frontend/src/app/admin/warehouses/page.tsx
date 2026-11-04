import type { Metadata } from "next";
import { PageHeader } from "@/components/common/data-display";
import { WarehouseManager } from "@/features/warehouses/warehouse-manager";

export const metadata: Metadata = { title: "Kho" };

export default function AdminWarehousesPage() {
  return (
    <div className="space-y-6">
      <PageHeader
        title="Kho"
        description="Kho giữ tồn và giao đơn online. Kho đang có tồn / đơn không xóa được — hãy ngừng hoạt động."
      />
      <WarehouseManager />
    </div>
  );
}
