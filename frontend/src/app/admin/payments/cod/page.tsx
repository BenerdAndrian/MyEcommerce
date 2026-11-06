import type { Metadata } from "next";
import { PageHeader } from "@/components/common/data-display";
import { CodParcels } from "@/features/payments-admin/cod-parcels";

export const metadata: Metadata = { title: "Thu hộ (COD)" };

export default function AdminCodPage() {
  return (
    <div className="space-y-6">
      <PageHeader
        title="Thu hộ (COD)"
        description="Tiền hãng vận chuyển thu hộ theo từng kiện. Hệ thống tự hỏi hãng định kỳ; chỉ xác nhận tay khi hãng báo lệch tiền hoặc không trả trạng thái."
      />
      <CodParcels />
    </div>
  );
}
