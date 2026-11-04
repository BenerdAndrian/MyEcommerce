"use client";

import { Search } from "lucide-react";
import Link from "next/link";
import { useRouter, useSearchParams } from "next/navigation";
import { useState } from "react";
import { StatusBadge } from "@/components/common/data-display";
import { DataTable, type Column } from "@/components/common/data-table";
import { Pagination } from "@/components/common/pagination";
import { Button } from "@/components/ui/button";
import { Alert, Badge } from "@/components/ui/feedback";
import { Input, Select } from "@/components/ui/input";
import { errorMessage } from "@/lib/api/errors";
import { formatDate } from "@/lib/format";
import { parseUserQuery, usersHref } from "./user-filters";
import { ACCOUNT_STATUS, ACCOUNT_STATUS_FILTERS, accountStatus, type AccountStatus } from "./user-status";
import { useAdminUsers, useRoleNames, type AdminUser } from "./users-api";

const COLUMNS: Column<AdminUser>[] = [
  {
    key: "account",
    header: "Tài khoản",
    cell: (user) => (
      <div className="min-w-48">
        <Link href={`/admin/users/${user.userID}`} className="font-medium hover:underline">
          {user.fullName || user.userName}
        </Link>
        <p className="text-xs text-muted-foreground">
          {user.fullName ? `${user.userName} · ` : ""}
          {user.email ?? user.phoneNumber ?? "—"}
        </p>
      </div>
    ),
  },
  {
    key: "roles",
    header: "Vai trò",
    cell: (user) => (
      <div className="flex flex-wrap gap-1">
        {user.roles.map((role) => (
          <Badge key={role} tone={role === user.roleName ? "ink" : "neutral"}>
            {role}
          </Badge>
        ))}
      </div>
    ),
  },
  {
    key: "email",
    header: "Email",
    cell: (user) =>
      user.email ? (
        <Badge tone={user.emailConfirmedAt ? "success" : "warning"}>
          {user.emailConfirmedAt ? "Đã xác thực" : "Chưa xác thực"}
        </Badge>
      ) : (
        <span className="text-muted-foreground">—</span>
      ),
  },
  { key: "status", header: "Trạng thái", cell: (user) => <StatusBadge value={accountStatus(user)} map={ACCOUNT_STATUS} /> },
  { key: "created", header: "Ngày tạo", cell: (user) => formatDate(user.createdAt), className: "whitespace-nowrap" },
];

// Danh sách tài khoản (Admin): tìm theo tên đăng nhập / email, lọc trạng thái + vai trò, phân trang; bấm dòng → chi tiết
export function UserList() {
  const router = useRouter();
  const params = useSearchParams();
  const query = parseUserQuery(params);
  const users = useAdminUsers(query);
  const roles = useRoleNames();
  const [search, setSearch] = useState(query.search ?? "");

  const go = (patch: Parameters<typeof usersHref>[1]) => router.replace(usersHref(query, patch), { scroll: false });

  return (
    <div className="space-y-4">
      <div className="flex flex-wrap items-end gap-3">
        <form
          className="flex min-w-64 flex-1 gap-2"
          role="search"
          onSubmit={(event) => {
            event.preventDefault();
            go({ search: search.trim() || undefined });
          }}
        >
          <Input
            aria-label="Tìm tài khoản"
            placeholder="Tên đăng nhập hoặc email"
            value={search}
            onChange={(event) => setSearch(event.target.value)}
          />
          <Button type="submit" variant="outline" size="icon" aria-label="Tìm">
            <Search />
          </Button>
        </form>
        <Select
          aria-label="Trạng thái"
          className="w-40"
          value={query.status}
          onChange={(event) => go({ status: event.target.value as AccountStatus | "all" })}
        >
          {ACCOUNT_STATUS_FILTERS.map((item) => (
            <option key={item.value} value={item.value}>
              {item.label}
            </option>
          ))}
        </Select>
        <Select
          aria-label="Vai trò"
          className="w-40"
          value={query.role ?? ""}
          onChange={(event) => go({ role: event.target.value || undefined })}
        >
          <option value="">Mọi vai trò</option>
          {(roles.data ?? []).map((role) => (
            <option key={role} value={role}>
              {role}
            </option>
          ))}
        </Select>
      </div>

      {users.isError ? <Alert tone="danger" title={errorMessage(users.error)} /> : null}

      <DataTable
        columns={COLUMNS}
        rows={users.data?.items}
        rowKey={(user) => user.userID}
        isLoading={users.isPending}
        emptyTitle="Không có tài khoản phù hợp"
      />

      {users.data ? (
        <div className="flex items-center justify-between gap-4">
          <p className="text-sm text-muted-foreground">{users.data.totalItems} tài khoản</p>
          <Pagination
            currentPage={users.data.currentPage}
            totalPages={users.data.totalPages}
            onPageChange={(page) => go({ page })}
          />
        </div>
      ) : null}
    </div>
  );
}
