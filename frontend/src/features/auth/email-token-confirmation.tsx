"use client";

import Link from "next/link";
import { useEffect, useRef, useState } from "react";
import { Button } from "@/components/ui/button";
import { Alert } from "@/components/ui/feedback";
import { Spinner } from "@/components/ui/spinner";
import { errorMessage } from "@/lib/api/errors";
import { submitEmailToken, type EmailTokenAction } from "./account-security-api";
import { useSession } from "./session-context";

// Nội dung mỗi loại liên kết trong email, khai báo một chỗ.
// signsOut: backend đổi security stamp → mọi phiên (kể cả phiên này) hết hiệu lực, phải đăng nhập lại.
const COPY: Record<EmailTokenAction, { pending: string; success: string; detail: string; signsOut: boolean }> = {
  "verify-email": {
    pending: "Đang xác thực email…",
    success: "Email đã được xác thực.",
    detail: "Bạn có thể nhận thông báo đơn hàng và lấy lại mật khẩu qua email này.",
    signsOut: false,
  },
  "confirm-email-change": {
    pending: "Đang xác nhận email mới…",
    success: "Đã đổi email.",
    detail: "Từ giờ thông báo và liên kết lấy lại mật khẩu gửi tới email mới. Mọi thiết bị đã được đăng xuất, hãy đăng nhập lại.",
    signsOut: true,
  },
  "cancel-email-change": {
    pending: "Đang hủy yêu cầu đổi email…",
    success: "Đã hủy yêu cầu đổi email.",
    detail: "Email của tài khoản giữ nguyên và mọi thiết bị đã được đăng xuất. Nếu bạn không yêu cầu đổi email, hãy đăng nhập lại và đổi mật khẩu ngay.",
    signsOut: true,
  },
};

type State = { status: "pending" } | { status: "success" } | { status: "error"; message: string };

// Trang mở từ liên kết trong email: tự gửi token một lần khi mở trang (token dùng một lần,
// ref chặn React gửi hai lần ở chế độ dev) rồi báo kết quả.
export function EmailTokenConfirmation({ action, token }: { action: EmailTokenAction; token?: string }) {
  const copy = COPY[action];
  const { logout } = useSession();
  const [state, setState] = useState<State>(
    token ? { status: "pending" } : { status: "error", message: "Liên kết thiếu mã xác nhận." },
  );
  const sent = useRef(false);

  useEffect(() => {
    if (!token || sent.current) return;
    sent.current = true;
    submitEmailToken(action, token).then(
      () => {
        // Phiên trên máy này cũng đã hết hiệu lực: xóa cookie để giao diện không còn coi là đang đăng nhập
        if (copy.signsOut) logout().catch(() => undefined);
        setState({ status: "success" });
      },
      (error: unknown) => setState({ status: "error", message: errorMessage(error) }),
    );
  }, [action, token, copy.signsOut, logout]);

  if (state.status === "pending") {
    return (
      <p className="flex items-center gap-3 text-sm text-muted-foreground">
        <Spinner /> {copy.pending}
      </p>
    );
  }

  return (
    <div className="space-y-4">
      {state.status === "success" ? (
        <Alert tone="success" title={copy.success}>
          {copy.detail}
        </Alert>
      ) : (
        <Alert tone="danger" title={state.message}>
          Liên kết có thể đã được dùng hoặc đã hết hạn. Vào khu tài khoản để gửi lại liên kết mới.
        </Alert>
      )}
      <Button asChild className="w-full">
        {state.status === "success" && copy.signsOut ? (
          <Link href="/login?next=/account/security">Đăng nhập lại</Link>
        ) : (
          <Link href="/account/security">Về bảo mật tài khoản</Link>
        )}
      </Button>
    </div>
  );
}
