"use client";

import { Search } from "lucide-react";
import { useRouter } from "next/navigation";
import { cn } from "@/lib/cn";

// Ô tìm kiếm dạng pill: gửi tới /products?search=… (trang danh sách đọc tham số và gọi backend)
export function SearchBox({ className, defaultValue }: { className?: string; defaultValue?: string }) {
  const router = useRouter();
  return (
    <form
      role="search"
      className={cn("relative", className)}
      onSubmit={(event) => {
        event.preventDefault();
        const value = String(new FormData(event.currentTarget).get("search") ?? "").trim();
        router.push(value ? `/products?search=${encodeURIComponent(value)}` : "/products");
      }}
    >
      <Search className="pointer-events-none absolute left-4 top-1/2 size-4 -translate-y-1/2 text-muted-foreground" />
      <input
        name="search"
        type="search"
        defaultValue={defaultValue}
        placeholder="Tìm sản phẩm, danh mục…"
        aria-label="Tìm sản phẩm"
        className="h-10 w-full rounded-full border border-transparent bg-muted pl-11 pr-4 text-sm placeholder:text-muted-foreground focus:border-foreground/20 focus:bg-card focus:outline-none"
      />
    </form>
  );
}
