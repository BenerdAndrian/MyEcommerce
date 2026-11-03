import { ChevronLeft, ChevronRight } from "lucide-react";
import Link from "next/link";
import { cn } from "@/lib/cn";

// Phân trang bằng liên kết (trang có URL riêng, chạy cả khi chưa tải JavaScript). Khớp PagedResult của backend (trang từ 1).
// `hrefFor(page)` do trang gọi truyền vào để giữ nguyên các bộ lọc khác trên URL.
export function LinkPagination({
  currentPage,
  totalPages,
  hrefFor,
}: {
  currentPage: number;
  totalPages: number;
  hrefFor: (page: number) => string;
}) {
  if (totalPages <= 1) return null;
  const pages = pageWindow(currentPage, totalPages);
  const item = "flex size-10 items-center justify-center rounded-full text-sm font-semibold";

  return (
    <nav aria-label="Phân trang" className="flex items-center justify-center gap-1.5">
      <PageLink href={currentPage > 1 ? hrefFor(currentPage - 1) : null} label="Trang trước" className={item}>
        <ChevronLeft className="size-4" />
      </PageLink>
      {pages.map((page, index) =>
        page === null ? (
          <span key={`gap-${index}`} className="px-1 text-muted-foreground">
            …
          </span>
        ) : (
          <Link
            key={page}
            href={hrefFor(page)}
            aria-current={page === currentPage ? "page" : undefined}
            className={cn(item, page === currentPage ? "bg-ink text-ink-foreground" : "hover:bg-muted")}
          >
            {page}
          </Link>
        ),
      )}
      <PageLink href={currentPage < totalPages ? hrefFor(currentPage + 1) : null} label="Trang sau" className={item}>
        <ChevronRight className="size-4" />
      </PageLink>
    </nav>
  );
}

function PageLink({
  href,
  label,
  className,
  children,
}: {
  href: string | null;
  label: string;
  className: string;
  children: React.ReactNode;
}) {
  if (!href) {
    return (
      <span aria-disabled className={cn(className, "text-muted-foreground/40")} aria-label={label}>
        {children}
      </span>
    );
  }
  return (
    <Link href={href} aria-label={label} className={cn(className, "border border-border hover:bg-card")}>
      {children}
    </Link>
  );
}

// Trang đầu, trang cuối và 1 trang mỗi bên trang hiện tại; khoảng trống thành "…"
export function pageWindow(current: number, total: number): (number | null)[] {
  const wanted = new Set([1, total, current - 1, current, current + 1].filter((page) => page >= 1 && page <= total));
  const sorted = [...wanted].sort((a, b) => a - b);
  const result: (number | null)[] = [];
  sorted.forEach((page, index) => {
    if (index > 0 && page - sorted[index - 1] > 1) result.push(null);
    result.push(page);
  });
  return result;
}
