"use client";

import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { useState, type ReactNode } from "react";
import { ApiError } from "@/lib/api/errors";
import { LoginRequiredProvider } from "@/features/auth/login-required";
import { SessionProvider } from "@/features/auth/session-context";
import { GuestSync } from "@/features/cart/guest-sync";
import { RealtimeProvider } from "@/features/realtime/realtime-provider";

// Provider phía client dùng chung toàn app: cache dữ liệu server (TanStack Query) + phiên đăng nhập
// + kênh realtime (gợi ý tải lại qua /bff/realtime) + hộp thoại "cần đăng nhập" + chuyển giỏ / yêu thích của khách vào tài khoản sau khi đăng nhập.
export function Providers({ children }: { children: ReactNode }) {
  const [queryClient] = useState(
    () =>
      new QueryClient({
        defaultOptions: {
          queries: {
            staleTime: 30_000,
            refetchOnWindowFocus: false,
            // Lỗi 4xx là lỗi nghiệp vụ / quyền: thử lại vô ích. Chỉ thử lại lỗi mạng / 5xx, tối đa 2 lần.
            retry: (failureCount, error) => !(error instanceof ApiError && error.status < 500) && failureCount < 2,
          },
          mutations: { retry: false },
        },
      }),
  );

  return (
    <QueryClientProvider client={queryClient}>
      <SessionProvider>
        <RealtimeProvider>
          <LoginRequiredProvider>
            {children}
            <GuestSync />
          </LoginRequiredProvider>
        </RealtimeProvider>
      </SessionProvider>
    </QueryClientProvider>
  );
}
