import type { Metadata } from "next";
import { PageHeader } from "@/components/common/data-display";
import { ModerationAccess } from "@/features/moderation/moderation-access";
import { BusinessSettings } from "@/features/settings/business-settings";

export const metadata: Metadata = { title: "Cài đặt kinh doanh" };

export default function BusinessSettingsPage() {
  return (
    <div className="space-y-6">
      <PageHeader
        title="Cài đặt kinh doanh"
        description="Các giá trị nghiệp vụ của cửa hàng (thời hạn, phí, điểm thưởng…). Mỗi lần đổi ghi lại lý do và người đổi."
      />
      <ModerationAccess title="Chỉ quản trị viên đổi được cài đặt kinh doanh">
        <BusinessSettings />
      </ModerationAccess>
    </div>
  );
}
