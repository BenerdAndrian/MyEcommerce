import type { Metadata } from "next";
import { PageHeader } from "@/components/common/data-display";
import { RankManager } from "@/features/promotions-admin/rank-manager";

export const metadata: Metadata = { title: "Hạng thành viên" };

export default function AdminRanksPage() {
  return (
    <div className="space-y-6">
      <PageHeader title="Hạng thành viên" description="Mức điểm xét hạng; khuyến mãi có thể giới hạn theo hạng." />
      <RankManager />
    </div>
  );
}
