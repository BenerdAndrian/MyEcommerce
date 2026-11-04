import type { Metadata } from "next";
import { PageHeader } from "@/components/common/data-display";
import { ShippingConfigView } from "@/features/shipping-config/shipping-config-view";

export const metadata: Metadata = { title: "Cấu hình giao hàng" };

export default function AdminShippingPage() {
  return (
    <div className="space-y-6">
      <PageHeader
        title="Cấu hình giao hàng"
        description="Giới hạn kiện, phương thức giao và hãng vận chuyển của từng kho."
      />
      <ShippingConfigView />
    </div>
  );
}
