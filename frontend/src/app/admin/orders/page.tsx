import type { Metadata } from "next";
import { PageHeader } from "@/components/common/data-display";
import { AdminOrderList } from "@/features/orders-admin/admin-order-list";

export const metadata: Metadata = { title: "Đơn hàng" };

export default function AdminOrdersPage() {
  return (
    <div className="space-y-6">
      <PageHeader
        title="Đơn hàng"
        description="Mọi đơn online và tại cửa hàng. Đơn chờ xác nhận được xác nhận ngay trên dòng."
      />
      <AdminOrderList />
    </div>
  );
}
