"use client";

import Link from "next/link";
import { usePathname } from "next/navigation";
import { cn } from "@/lib/cn";
import { useSession } from "@/features/auth/session-context";
import { visibleNav } from "./admin-nav";

export function AdminSidebar() {
  const pathname = usePathname();
  const { user } = useSession();
  const items = visibleNav(user?.roles ?? []);

  return (
    <nav aria-label="Quản trị" className="flex gap-1 overflow-x-auto md:flex-col">
      {items.map(({ href, label, icon: Icon }) => {
        const active = href === "/admin" ? pathname === href : pathname.startsWith(href);
        return (
          <Link
            key={href}
            href={href}
            aria-current={active ? "page" : undefined}
            className={cn(
              "flex items-center gap-2 whitespace-nowrap rounded-md px-3 py-2 text-sm",
              active ? "bg-primary/10 font-medium text-primary" : "hover:bg-muted",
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
