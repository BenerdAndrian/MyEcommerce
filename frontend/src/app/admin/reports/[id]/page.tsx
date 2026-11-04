import type { Metadata } from "next";
import { Suspense } from "react";
import { notFound } from "next/navigation";
import { PageHeader } from "@/components/common/data-display";
import { Skeleton } from "@/components/ui/feedback";
import { ModerationAccess } from "@/features/moderation/moderation-access";
import { ReportDetail } from "@/features/moderation/report-detail";
export const metadata: Metadata = { title: "Chi tiết báo cáo" };
async function Content({ params }: { params: Promise<{ id: string }> }) {
  const id = Number((await params).id);
  if (!Number.isSafeInteger(id) || id < 1) notFound();
  return (
    <ModerationAccess>
      <ReportDetail id={id} />
    </ModerationAccess>
  );
}
export default function Page({ params }: { params: Promise<{ id: string }> }) {
  return (
    <div className="space-y-6">
      <PageHeader title="Chi tiết báo cáo" />
      <Suspense fallback={<Skeleton className="h-40" />}>
        <Content params={params} />
      </Suspense>
    </div>
  );
}
