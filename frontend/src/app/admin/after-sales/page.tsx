import type { Metadata } from "next";
import { PageHeader } from "@/components/common/data-display";
import { AdminAfterSaleList } from "@/features/after-sales-admin/admin-after-sale-list";

export const metadata: Metadata = { title: "Đổi / trả" };

export default function AdminAfterSalesPage() {
  return (
    <div className="space-y-6">
      <PageHeader
        title="Đổi / trả"
        description="Duyệt yêu cầu, theo dõi hàng trả về kho, kiểm hàng, gửi hàng đổi hoặc gửi trả lại hàng không đạt."
      />
      <AdminAfterSaleList />
    </div>
  );
}
