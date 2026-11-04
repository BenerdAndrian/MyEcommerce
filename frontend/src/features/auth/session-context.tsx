"use client";

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { createContext, use, type ReactNode } from "react";
import { toApiError } from "@/lib/api/errors";
import type { SessionUser } from "@/lib/auth/token";

// Phiên đăng nhập phía client: đọc /bff/auth/session (claim của token, không có token), đăng nhập / đăng xuất qua BFF.
// Một nơi duy nhất; component chỉ gọi useSession().

type LoginInput = { username: string; password: string };
type LoginResult = { user: SessionUser; deletionRequestCancelled: boolean };

type SessionValue = {
  user: SessionUser | null;
  isLoading: boolean;
  login: (input: LoginInput) => Promise<LoginResult>;
  logout: () => Promise<void>;
  // Đăng xuất rồi tải lại hẳn trang đích: Next giữ các trang đã xem (ẩn) trong bộ nhớ trình duyệt,
  // chuyển trang phía client sẽ để lại dữ liệu / ô mật khẩu của người trước → tải lại để xóa sạch
  signOut: (redirectTo: string) => Promise<void>;
};

const SessionContext = createContext<SessionValue | null>(null);
export const SESSION_QUERY_KEY = ["session"] as const;

async function postJson<T>(url: string, body?: unknown): Promise<T> {
  const response = await fetch(url, {
    method: "POST",
    headers: body ? { "Content-Type": "application/json" } : undefined,
    body: body ? JSON.stringify(body) : undefined,
  });
  const data = response.status === 204 ? null : await response.json().catch(() => null);
  if (!response.ok) throw toApiError(response.status, data);
  return data as T;
}

export function SessionProvider({ children }: { children: ReactNode }) {
  const queryClient = useQueryClient();
  const session = useQuery({
    queryKey: SESSION_QUERY_KEY,
    queryFn: async () => {
      const response = await fetch("/bff/auth/session", { cache: "no-store" });
      const data = (await response.json()) as { user: SessionUser | null };
      return data.user;
    },
    staleTime: 60_000,
  });

  const login = useMutation({
    mutationFn: (input: LoginInput) => postJson<LoginResult>("/bff/auth/login", input),
    onSuccess: (result) => {
      // Dữ liệu cache của người trước (nếu có) không được lộ sang người sau
      queryClient.clear();
      queryClient.setQueryData(SESSION_QUERY_KEY, result.user);
    },
  });

  const logout = useMutation({
    mutationFn: () => postJson<null>("/bff/auth/logout"),
    onSettled: () => {
      queryClient.clear();
      queryClient.setQueryData(SESSION_QUERY_KEY, null);
    },
  });

  const value: SessionValue = {
    user: session.data ?? null,
    isLoading: session.isPending,
    login: login.mutateAsync,
    logout: async () => {
      await logout.mutateAsync();
    },
    signOut: async (redirectTo) => {
      // Phiên ở backend có thể đã hết hiệu lực; lỗi khi xóa cookie không chặn việc rời trang
      await logout.mutateAsync().catch(() => undefined);
      window.location.replace(redirectTo);
    },
  };
  return <SessionContext value={value}>{children}</SessionContext>;
}

export function useSession(): SessionValue {
  const value = use(SessionContext);
  if (!value) throw new Error("useSession phải nằm trong <SessionProvider>");
  return value;
}
