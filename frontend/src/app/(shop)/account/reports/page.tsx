import type { Metadata } from "next";
import { Suspense } from "react";
import { PageHeader } from "@/components/common/data-display";
import { Skeleton } from "@/components/ui/feedback";
import { MyReports } from "@/features/reports/my-reports";
export const metadata: Metadata = { title: "Báo cáo của tôi" };
export default function Page() {
  return (
    <div className="space-y-6">
      <PageHeader title="Báo cáo của tôi" description="Theo dõi phản hồi và rút báo cáo đang chờ xử lý." />
      <Suspense fallback={<Skeleton className="h-40" />}>
        <MyReports />
      </Suspense>
    </div>
  );
}
