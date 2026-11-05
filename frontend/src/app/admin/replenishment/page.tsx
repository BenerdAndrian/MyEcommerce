import type { Metadata } from "next";
import { Suspense } from "react";
import { PageHeader } from "@/components/common/data-display";
import { Skeleton } from "@/components/ui/feedback";
import { ReplenishmentList } from "@/features/inventory/replenishment-list";

export const metadata: Metadata = { title: "Bổ sung hàng" };

export default function ReplenishmentPage() {
  return (
    <div className="space-y-6">
      <PageHeader
        title="Bổ sung hàng"
        description="Kho xin thêm hàng (hết hàng, dưới ngưỡng tồn); quản trị viên duyệt rồi đáp ứng bằng điều chuyển từ kho khác."
      />
      <Suspense fallback={<Skeleton className="h-64" />}>
        <ReplenishmentList />
      </Suspense>
    </div>
  );
}
