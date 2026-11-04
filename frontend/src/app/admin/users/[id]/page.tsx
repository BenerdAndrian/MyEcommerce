import { Suspense } from "react";
import { Skeleton } from "@/components/ui/feedback";
import type { Metadata } from "next";
import { notFound } from "next/navigation";
import { UserDetailView } from "@/features/users/user-detail";

export const metadata: Metadata = { title: "Chi tiết tài khoản" };

async function Detail({ params }: { params: Promise<{ id: string }> }) {
  const id = Number((await params).id);
  if (!Number.isInteger(id) || id <= 0) notFound();
  return <UserDetailView userId={id} />;
}

// Đọc params phải nằm trong Suspense của chính trang (Next chặn khi chuyển trang tức thì nếu không có)
export default function AdminUserDetailPage({ params }: PageProps<"/admin/users/[id]">) {
  return (
    <Suspense fallback={<Skeleton className="h-96" />}>
      <Detail params={params} />
    </Suspense>
  );
}
