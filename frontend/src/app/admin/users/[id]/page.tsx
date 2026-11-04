import type { Metadata } from "next";
import { notFound } from "next/navigation";
import { UserDetailView } from "@/features/users/user-detail";

export const metadata: Metadata = { title: "Chi tiết tài khoản" };

async function Detail({ params }: { params: Promise<{ id: string }> }) {
  const id = Number((await params).id);
  if (!Number.isInteger(id) || id <= 0) notFound();
  return <UserDetailView userId={id} />;
}

// Khung quản trị đã bọc nội dung trong Suspense (StaffGate)
export default function AdminUserDetailPage({ params }: PageProps<"/admin/users/[id]">) {
  return <Detail params={params} />;
}
