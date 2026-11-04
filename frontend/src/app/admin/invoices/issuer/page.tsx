import type { Metadata } from "next";
import { PageHeader } from "@/components/common/data-display";
import { IssuerProfileScreen } from "@/features/invoices-admin/issuer-profile";

export const metadata: Metadata = { title: "Hồ sơ người bán" };

// Admin khai, Kế toán duyệt (backend kiểm vai trò ở từng API)
export default function IssuerProfilePage() {
  return (
    <div className="space-y-6">
      <PageHeader
        title="Hồ sơ người bán"
        description="Thông tin in trên hóa đơn điện tử và diện pháp lý của cửa hàng. Cần kế toán duyệt trước khi phát hành qua nhà cung cấp thật."
      />
      <IssuerProfileScreen />
    </div>
  );
}
