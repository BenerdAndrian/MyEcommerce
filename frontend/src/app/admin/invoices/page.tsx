import type { Metadata } from "next";
import { Suspense } from "react";
import { PageHeader } from "@/components/common/data-display";
import { Skeleton } from "@/components/ui/feedback";
import { InvoiceList } from "@/features/invoices-admin/invoice-list";

export const metadata: Metadata = { title: "Hóa đơn điện tử" };

// Kế toán (Admin / Accountant): backend kiểm vai trò ở mọi API
export default function InvoicesPage() {
  return (
    <div className="space-y-6">
      <PageHeader
        title="Hóa đơn điện tử"
        description="Hóa đơn bán hàng lập tự động khi đơn giao thành công. Xử lý hóa đơn lỗi, điều chỉnh khi hoàn tiền, thay thế khi lập sai."
      />
      <Suspense fallback={<Skeleton className="h-96" />}>
        <InvoiceList />
      </Suspense>
    </div>
  );
}
