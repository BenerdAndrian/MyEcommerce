import type { Metadata } from "next";
import { PageHeader } from "@/components/common/data-display";
import { AdminDashboard } from "@/features/statistics/admin-dashboard";

export const metadata: Metadata = { title: "Quản trị" };

export default function AdminHomePage() {
  return (
    <div className="space-y-6">
      <PageHeader title="Tổng quan" description="Doanh thu, đơn hàng, sản phẩm bán chạy và hàng sắp hết." />
      <AdminDashboard />
    </div>
  );
}
