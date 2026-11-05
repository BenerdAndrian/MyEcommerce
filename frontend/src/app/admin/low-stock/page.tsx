import type { Metadata } from "next";
import { PageHeader } from "@/components/common/data-display";
import { LowStockView } from "@/features/inventory/low-stock-view";

export const metadata: Metadata = { title: "Hàng sắp hết" };

export default function LowStockPage() {
  return (
    <div className="space-y-6">
      <PageHeader
        title="Hàng sắp hết"
        description="Hàng còn bán được dưới ngưỡng tồn tối thiểu của kho, ngưỡng đã đặt và thông báo nhắc hàng chạm ngưỡng."
      />
      <LowStockView />
    </div>
  );
}
