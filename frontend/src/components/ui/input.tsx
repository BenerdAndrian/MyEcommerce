"use client";

import { cn } from "@/lib/cn";

// Ô nhập, ô nhiều dòng, ô chọn dùng chung một kiểu viền / focus / lỗi (aria-invalid → viền đỏ).
const fieldBase =
  "w-full rounded-xl border border-border bg-card px-4 text-sm placeholder:text-muted-foreground " +
  "focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring disabled:cursor-not-allowed disabled:opacity-50 " +
  "aria-invalid:border-danger aria-invalid:focus-visible:ring-danger";

// Ô số đang được chọn: lăn chuột (để cuộn trang) thì trình duyệt tự tăng / giảm giá trị — từng làm giá 13 000 thành 12 998.
// Rời ô trước khi lăn: trang vẫn cuộn, giá trị giữ nguyên. Gõ phím / mũi tên vẫn đổi số như thường.
export function Input({ className, onWheel, ...props }: React.ComponentProps<"input">) {
  return (
    <input
      className={cn(fieldBase, "h-11", className)}
      onWheel={(event) => {
        if (props.type === "number" && document.activeElement === event.currentTarget) event.currentTarget.blur();
        onWheel?.(event);
      }}
      {...props}
    />
  );
}

export function Textarea({ className, ...props }: React.ComponentProps<"textarea">) {
  return <textarea className={cn(fieldBase, "min-h-24 py-3", className)} {...props} />;
}

export function Select({ className, ...props }: React.ComponentProps<"select">) {
  return <select className={cn(fieldBase, "h-11 pr-8", className)} {...props} />;
}

export function Label({ className, ...props }: React.ComponentProps<"label">) {
  return <label className={cn("text-xs font-semibold uppercase tracking-wider leading-none", className)} {...props} />;
}
