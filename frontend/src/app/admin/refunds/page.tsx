import type { Metadata } from "next";
import { PageHeader } from "@/components/common/data-display";
import { RefundReview } from "@/features/refunds-admin/refund-review";

export const metadata: Metadata = { title: "Hoàn tiền" };

export default function AdminRefundsPage() {
  return (
    <div className="space-y-6">
      <PageHeader
        title="Hoàn tiền"
        description="Duyệt khoản hoàn, hoàn qua cổng thanh toán hoặc hoàn tay rồi xác nhận kèm mã tham chiếu. Duyệt chưa phải là đã hoàn."
      />
      <RefundReview />
    </div>
  );
}
