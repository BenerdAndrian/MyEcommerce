import type { Metadata } from "next";
import { PageHeader } from "@/components/common/data-display";
import { UserList } from "@/features/users/user-list";

export const metadata: Metadata = { title: "Người dùng" };

export default function AdminUsersPage() {
  return (
    <div className="space-y-6">
      <PageHeader title="Người dùng" description="Tài khoản khách hàng và nhân viên: trạng thái, vai trò, khóa / mở khóa." />
      <UserList />
    </div>
  );
}
