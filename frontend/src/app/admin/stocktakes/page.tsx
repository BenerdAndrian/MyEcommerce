import type { Metadata } from "next";
import { PageHeader } from "@/components/common/data-display";
import { StocktakeList } from "@/features/inventory/stocktake-list";

export const metadata: Metadata = { title: "Kiểm kê" };

export default function StocktakesPage() {
  return (
    <div className="space-y-6">
      <PageHeader
        title="Kiểm kê"
        description="Đếm hàng thực tế theo kho (đếm mù), nộp để duyệt; chênh lệch được ghi vào sổ kho theo giá vốn."
      />
      <StocktakeList />
    </div>
  );
}
