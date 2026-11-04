import type { Metadata } from "next";
import { AfterSaleList } from "@/features/after-sales/after-sale-list";

export const metadata: Metadata = { title: "Đổi / trả" };

export default function ReturnsPage() {
  return <AfterSaleList />;
}
