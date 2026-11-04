import type { Metadata } from "next";
import { Suspense } from "react";
import { PageHeader } from "@/components/common/data-display";
import { Skeleton } from "@/components/ui/feedback";
import { ReportReasons } from "@/features/moderation/report-reasons";
import { ModerationAccess } from "@/features/moderation/moderation-access";
export const metadata: Metadata = { title: "Lý do báo cáo" };
export default function Page() {
  return (
    <div className="space-y-6">
      <PageHeader title="Lý do báo cáo" description="Quản lý các lý do khách có thể chọn khi báo cáo nội dung." />
      <Suspense fallback={<Skeleton className="h-40" />}>
        <ModerationAccess>
          <ReportReasons />
        </ModerationAccess>
      </Suspense>
    </div>
  );
}
