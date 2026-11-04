import type { Metadata } from "next";
import { PageHeader } from "@/components/common/data-display";
import { ExchangeRates } from "@/features/currencies/exchange-rates";
import { ModerationAccess } from "@/features/moderation/moderation-access";

export const metadata: Metadata = { title: "Tỷ giá" };

export default function ExchangeRatesPage() {
  return (
    <div className="space-y-6">
      <PageHeader
        title="Tỷ giá"
        description="Quy đổi báo giá vận chuyển quốc tế sang VND. Tỷ giá mới không sửa tỷ giá cũ; đơn đã đặt giữ tỷ giá lúc đặt."
      />
      <ModerationAccess title="Chỉ quản trị viên quản lý tỷ giá">
        <ExchangeRates />
      </ModerationAccess>
    </div>
  );
}
