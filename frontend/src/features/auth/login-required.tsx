"use client";

import { LogIn, UserPlus } from "lucide-react";
import Link from "next/link";
import { createContext, use, useCallback, useState, type ReactNode } from "react";
import { Button } from "@/components/ui/button";
import { Dialog } from "@/components/ui/dialog";

// Một chỗ cho mọi hành động cần đăng nhập: thay vì chuyển trang ngay, hiện hộp thoại báo cần đăng nhập
// với hai nút Đăng nhập / Đăng ký; bấm nút mới sang trang đó, xong quay lại đúng trang đang xem (?next=).
// Dùng: const requireLogin = useRequireLogin(); if (!user) return requireLogin("Đăng nhập để thanh toán.");

type Request = { message: string; next: string };
const LoginRequiredContext = createContext<((message?: string, next?: string) => void) | null>(null);

const DEFAULT_MESSAGE = "Bạn cần đăng nhập để tiếp tục.";

export function LoginRequiredProvider({ children }: { children: ReactNode }) {
  const [request, setRequest] = useState<Request | null>(null);

  // Trang quay lại mặc định = trang đang xem lúc mở hộp thoại (đọc lúc bấm, không cần useSearchParams ở gốc app)
  const open = useCallback((message?: string, next?: string) => {
    setRequest({ message: message ?? DEFAULT_MESSAGE, next: next ?? window.location.pathname + window.location.search });
  }, []);
  const close = () => setRequest(null);
  const next = encodeURIComponent(request?.next ?? "/");

  return (
    <LoginRequiredContext value={open}>
      {children}
      <Dialog open={request !== null} onClose={close} title="Cần đăng nhập" description={request?.message}>
        <p className="text-sm text-muted-foreground">
          Giỏ hàng và danh sách yêu thích bạn đã thêm sẽ được giữ lại sau khi đăng nhập.
        </p>
        <div className="grid gap-2 sm:grid-cols-2">
          <Button asChild size="lg" onClick={close}>
            <Link href={`/login?next=${next}`}>
              <LogIn /> Đăng nhập
            </Link>
          </Button>
          <Button asChild size="lg" variant="outline" onClick={close}>
            <Link href={`/register?next=${next}`}>
              <UserPlus /> Đăng ký
            </Link>
          </Button>
        </div>
      </Dialog>
    </LoginRequiredContext>
  );
}

export function useRequireLogin() {
  const open = use(LoginRequiredContext);
  if (!open) throw new Error("useRequireLogin phải nằm trong <LoginRequiredProvider>");
  return open;
}
