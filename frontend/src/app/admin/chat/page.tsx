import type { Metadata } from "next";
import { Suspense } from "react";
import Link from "next/link";
import { PageHeader } from "@/components/common/data-display";
import { Button } from "@/components/ui/button";
import { Skeleton } from "@/components/ui/feedback";
import { StaffInbox } from "@/features/chat/staff-inbox";

export const metadata: Metadata = { title: "Chat với khách" };

// Hộp chat nhân viên; người chưa được cấp quyền chat nhận lỗi 403 của backend ngay trong hàng chờ
export default function AdminChatPage() {
  return (
    <div className="space-y-6">
      <PageHeader
        title="Chat với khách"
        description="Nhận hội thoại đang chờ, trả lời, trả về hàng chờ hoặc đóng."
        actions={
          <Button asChild variant="outline" size="sm">
            <Link href="/admin/chat/settings">Cấu hình chat</Link>
          </Button>
        }
      />
      <Suspense fallback={<Skeleton className="h-96" />}>
        <StaffInbox />
      </Suspense>
    </div>
  );
}
