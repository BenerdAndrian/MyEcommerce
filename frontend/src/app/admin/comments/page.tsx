import type { Metadata } from "next";
import { Suspense } from "react";
import { PageHeader } from "@/components/common/data-display";
import { Skeleton } from "@/components/ui/feedback";
import { CommentModeration } from "@/features/moderation/comment-moderation";
import { ModerationAccess } from "@/features/moderation/moderation-access";
export const metadata: Metadata = { title: "Kiểm duyệt bình luận" };
export default function Page() {
  return (
    <div className="space-y-6">
      <PageHeader title="Kiểm duyệt bình luận" description="Xem nội dung, ẩn / hiện và trả lời với tư cách cửa hàng." />
      <Suspense fallback={<Skeleton className="h-40" />}>
        <ModerationAccess>
          <CommentModeration />
        </ModerationAccess>
      </Suspense>
    </div>
  );
}
