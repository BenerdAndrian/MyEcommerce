import type { Metadata } from "next";
import { PageHeader } from "@/components/common/data-display";
import { CampaignList } from "@/features/promotions-admin/campaign-admin";

export const metadata: Metadata = { title: "Chiến dịch" };

export default function AdminCampaignsPage() {
  return (
    <div className="space-y-6">
      <PageHeader title="Chiến dịch" description="Đợt sale có tiêu đề, ảnh banner và nhóm khuyến mãi đi kèm." />
      <CampaignList />
    </div>
  );
}
