import type { Metadata } from "next";
import { PageHeader } from "@/components/common/data-display";
import { CancelRequestReview } from "@/features/orders-admin/cancel-request-review";

export const metadata: Metadata = { title: "Yêu cầu hủy" };

export default function AdminCancelRequestsPage() {
  return (
    <div className="space-y-6">
      <PageHeader
        title="Yêu cầu hủy"
        description="Đơn đã có vận đơn: hủy vận đơn với hãng trước, rồi duyệt (hủy đơn + hoàn tiền) hoặc từ chối kèm lý do."
      />
      <CancelRequestReview />
    </div>
  );
}
