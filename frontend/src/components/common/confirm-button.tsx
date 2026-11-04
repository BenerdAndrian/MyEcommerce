"use client";

import { useState } from "react";
import { Button } from "@/components/ui/button";

// Nút cho thao tác khó hoàn tác (xóa…): bấm lần đầu chỉ hỏi lại ngay tại chỗ, bấm "Xác nhận" mới chạy.
// Không dùng hộp thoại của trình duyệt (window.confirm) để giữ giao diện thống nhất và test được.
export function ConfirmButton({
  children,
  confirmLabel = "Xác nhận",
  onConfirm,
  loading,
  disabled,
  size = "sm",
}: {
  children: React.ReactNode;
  confirmLabel?: string;
  onConfirm: () => void | Promise<void>;
  loading?: boolean;
  disabled?: boolean;
  size?: "sm" | "md";
}) {
  const [asking, setAsking] = useState(false);

  if (!asking) {
    return (
      <Button type="button" variant="ghost" size={size} disabled={disabled} onClick={() => setAsking(true)}>
        {children}
      </Button>
    );
  }
  return (
    <span className="inline-flex gap-1">
      <Button
        type="button"
        variant="danger"
        size={size}
        loading={loading}
        onClick={async () => {
          await onConfirm();
          setAsking(false);
        }}
      >
        {confirmLabel}
      </Button>
      <Button type="button" variant="ghost" size={size} onClick={() => setAsking(false)}>
        Thôi
      </Button>
    </span>
  );
}
