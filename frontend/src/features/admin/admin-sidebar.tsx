"use client";

import Link from "next/link";
import { usePathname } from "next/navigation";
import { cn } from "@/lib/cn";
import { useSession } from "@/features/auth/session-context";
import { activeNavHref, visibleNav } from "./admin-nav";

// Menu quản trị trên nền tối: mục đang mở nổi bật bằng màu nhấn. Màn hẹp: dải ngang cuộn được.
export function AdminSidebar() {
  const pathname = usePathname();
  const { user } = useSession();
  const items = visibleNav(user?.roles ?? []);
  const current = activeNavHref(pathname, items);

  return (
    <nav aria-label="Quản trị" className="flex gap-1 overflow-x-auto [scrollbar-width:none] md:flex-col">
      {items.map(({ href, label, icon: Icon }) => {
        const active = href === current;
        return (
          <Link
            key={href}
            href={href}
            aria-current={active ? "page" : undefined}
            className={cn(
              "flex items-center gap-3 whitespace-nowrap rounded-xl px-3 py-2.5 text-sm font-medium transition-colors",
              active ? "bg-accent text-accent-foreground" : "text-ink-foreground/70 hover:bg-ink-foreground/10",
            )}
          >
            <Icon className="size-4" />
            {label}
          </Link>
        );
      })}
    </nav>
  );
}
