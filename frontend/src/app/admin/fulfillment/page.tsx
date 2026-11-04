import type { Metadata } from "next";
import { PageHeader } from "@/components/common/data-display";
import { WarehouseQueue } from "@/features/fulfillment/warehouse-queue";

export const metadata: Metadata = { title: "Đóng gói" };

export default function AdminFulfillmentPage() {
  return (
    <div className="space-y-6">
      <PageHeader title="Đóng gói" description="Đơn được phân về kho: đóng gói, xác nhận, mua nhãn vận chuyển." />
      <WarehouseQueue />
    </div>
  );
}
