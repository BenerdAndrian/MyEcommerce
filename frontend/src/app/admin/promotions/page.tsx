import type { Metadata } from "next";
import { PageHeader } from "@/components/common/data-display";
import { PromotionList } from "@/features/promotions-admin/promotion-list";

export const metadata: Metadata = { title: "Khuyến mãi" };

export default function AdminPromotionsPage() {
  return (
    <div className="space-y-6">
      <PageHeader
        title="Khuyến mãi"
        description="Khuyến mãi tự áp dụng khi đủ điều kiện, hoặc cần khách nhập mã (voucher cấp riêng / coupon công khai)."
      />
      <PromotionList />
    </div>
  );
}
