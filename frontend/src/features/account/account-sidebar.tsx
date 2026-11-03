"use client";

import Link from "next/link";
import { usePathname } from "next/navigation";
import { cn } from "@/lib/cn";
import { ACCOUNT_NAV } from "./account-nav";

// Menu bên trái khu tài khoản (màn hẹp: dải ngang cuộn được)
export function AccountSidebar() {
  const pathname = usePathname();
  return (
    <nav aria-label="Tài khoản" className="flex gap-2 overflow-x-auto [scrollbar-width:none] lg:flex-col lg:gap-1">
      {ACCOUNT_NAV.map(({ href, label, icon: Icon }) => {
        const active = href === "/account" ? pathname === href : pathname.startsWith(href);
        return (
          <Link
            key={href}
            href={href}
            aria-current={active ? "page" : undefined}
            className={cn(
              "flex shrink-0 items-center gap-3 rounded-full px-4 py-2 text-sm font-medium transition-colors lg:rounded-xl",
              active ? "bg-ink text-ink-foreground" : "bg-muted hover:bg-secondary lg:bg-transparent",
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
