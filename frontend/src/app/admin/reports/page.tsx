import type { Metadata } from "next";
import { Suspense } from "react";
import { PageHeader } from "@/components/common/data-display";
import { Skeleton } from "@/components/ui/feedback";
import { ReportList } from "@/features/moderation/report-list";
import { ModerationAccess } from "@/features/moderation/moderation-access";
export const metadata: Metadata = { title: "Báo cáo vi phạm" };
export default function Page() {
  return (
    <div className="space-y-6">
      <PageHeader title="Báo cáo vi phạm" description="Kiểm tra phản ánh của khách và ghi nhận kết quả xử lý." />
      <Suspense fallback={<Skeleton className="h-40" />}>
        <ModerationAccess>
          <ReportList />
        </ModerationAccess>
      </Suspense>
    </div>
  );
}
