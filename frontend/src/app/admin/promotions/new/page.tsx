import type { Metadata } from "next";
import { PromotionEditorPage } from "@/features/promotions-admin/promotion-editor";

export const metadata: Metadata = { title: "Thêm khuyến mãi" };

export default function NewPromotionPage() {
  return <PromotionEditorPage id={null} />;
}
