import type { Metadata } from "next";
import { PageHeader } from "@/components/common/data-display";

export const metadata: Metadata = { title: "Quản trị" };

export default function AdminHomePage() {
  return <PageHeader title="Tổng quan" description="Các màn hình quản trị sẽ được thêm dần theo từng luồng." />;
}
