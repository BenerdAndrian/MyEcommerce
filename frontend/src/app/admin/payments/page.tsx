import type { Metadata } from "next";
import { PageHeader } from "@/components/common/data-display";
import { ReconciliationQueue } from "@/features/payments-admin/reconciliation-queue";

export const metadata: Metadata = { title: "Đối soát thanh toán" };

export default function AdminPaymentsPage() {
  return (
    <div className="space-y-6">
      <PageHeader
        title="Đối soát thanh toán"
        description="Thanh toán online mà cổng chưa trả kết quả. Hệ thống tự hỏi lại; đơn chỉ bị hủy khi cổng xác nhận chưa thanh toán."
      />
      <ReconciliationQueue />
    </div>
  );
}
