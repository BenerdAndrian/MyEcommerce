"use client";
import { EmptyState } from "@/components/common/data-display";
import { Skeleton } from "@/components/ui/feedback";
import { useSession } from "@/features/auth/session-context";

// Chỉ mount màn hình / gọi API khi là Admin; backend vẫn kiểm quyền độc lập.
export function ModerationAccess({
  children,
  title = "Chỉ quản trị viên được kiểm duyệt nội dung",
}: {
  children: React.ReactNode;
  title?: string;
}) {
  const { user, isLoading } = useSession();
  if (isLoading) return <Skeleton className="h-32" />;
  if (!user?.roles.includes("Admin")) return <EmptyState title={title} />;
  return children;
}
