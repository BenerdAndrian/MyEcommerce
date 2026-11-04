"use client";

import { keepPreviousData, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import type { PagedResult } from "@/features/catalog/types";
import { api } from "@/lib/api/client";
import type { AccountStatus } from "./user-status";

// Tài khoản như GET api/User (Admin) trả: danh sách và chi tiết dùng chung một kiểu
export type AdminUser = {
  userID: number;
  userName: string;
  email: string | null;
  phoneNumber: string | null;
  phoneVerifiedAt: string | null;
  fullName: string | null;
  roleID: number;
  roleName: string;
  roles: string[];
  avatarUrl: string | null;
  createdAt: string;
  emailConfirmedAt: string | null;
  lockedAt: string | null;
  lockReason: string | null;
  deletedAt: string | null;
  deletionRequestedAt: string | null;
  deletionScheduledAt: string | null;
  deletionReason: string | null;
};

export type UserQuery = {
  search?: string;
  status: AccountStatus | "all";
  role?: string;
  page: number;
};

export type LockReason = { reasonTemplateId: number; title: string; text: string };

const USERS_KEY = ["admin-users"] as const;
// ReasonPurpose.AccountLock của backend
const ACCOUNT_LOCK_PURPOSE = 3;

export function useAdminUsers(query: UserQuery) {
  return useQuery({
    queryKey: [...USERS_KEY, "list", query],
    queryFn: async () =>
      (
        await api.GET("/api/User", {
          params: {
            query: {
              Search: query.search || undefined,
              Status: query.status,
              Role: query.role || undefined,
              CurrentPage: query.page,
              PageSize: 20,
            },
          },
        })
      ).data as unknown as PagedResult<AdminUser>,
    // Đổi trang / bộ lọc vẫn giữ bảng cũ trong lúc tải (không nháy khung chờ)
    placeholderData: keepPreviousData,
  });
}

export function useAdminUser(userId: number) {
  return useQuery({
    queryKey: [...USERS_KEY, "detail", userId],
    queryFn: async () =>
      (await api.GET("/api/User/{id}", { params: { path: { id: userId } } })).data as unknown as AdminUser,
  });
}

// Mọi vai trò của hệ thống (để chọn thêm); danh mục ít đổi
export function useRoleNames() {
  return useQuery({
    queryKey: ["roles"],
    queryFn: async () =>
      ((await api.GET("/api/Role")).data as unknown as { roleID: number; roleName: string }[]).map(
        (role) => role.roleName,
      ),
    staleTime: 10 * 60_000,
  });
}

export function useLockReasons() {
  return useQuery({
    queryKey: ["reason-templates", ACCOUNT_LOCK_PURPOSE],
    queryFn: async () =>
      (
        await api.GET("/api/reason-templates", {
          params: { query: { purpose: ACCOUNT_LOCK_PURPOSE } },
        })
      ).data as unknown as LockReason[],
  });
}

// Mọi thao tác trên một tài khoản: xong thì tải lại chi tiết + danh sách (trạng thái / vai trò hiện ở cả hai)
export type UserAction =
  | { kind: "lock"; reasonTemplateId: number | null; reason: string | null }
  | { kind: "unlock" }
  | { kind: "addRole"; roleName: string }
  | { kind: "removeRole"; roleName: string }
  | { kind: "close" };

export function useUserAction(userId: number) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (action: UserAction) => {
      const id = { params: { path: { id: userId } } };
      const role = (roleName: string) => ({ params: { path: { userId, roleName } } });
      switch (action.kind) {
        case "lock":
          await api.PATCH("/api/User/{id}/lock", {
            ...id,
            body: { reasonTemplateId: action.reasonTemplateId, reason: action.reason },
          });
          return;
        case "unlock":
          await api.PATCH("/api/User/{id}/unlock", id);
          return;
        case "addRole":
          await api.PUT("/api/admin/users/{userId}/roles/{roleName}", role(action.roleName));
          return;
        case "removeRole":
          await api.DELETE("/api/admin/users/{userId}/roles/{roleName}", role(action.roleName));
          return;
        case "close":
          await api.DELETE("/api/User/{id}", id);
          return;
      }
    },
    onSuccess: () => queryClient.invalidateQueries({ queryKey: USERS_KEY }),
  });
}
