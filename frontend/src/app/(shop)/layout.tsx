import Link from "next/link";
import { AccountMenu } from "@/features/auth/account-menu";

// Khung storefront (khách hàng): header + nội dung + footer. Phần phụ thuộc phiên (AccountMenu) là client, nên khung prerender được.
export default function ShopLayout({ children }: LayoutProps<"/">) {
  return (
    <>
      <header className="sticky top-0 z-20 border-b border-border bg-background/90 backdrop-blur">
        <div className="mx-auto flex h-14 max-w-6xl items-center justify-between gap-4 px-4">
          <Link href="/" className="text-lg font-semibold">
            Cửa hàng
          </Link>
          <nav className="flex items-center gap-4 text-sm" aria-label="Điều hướng chính">
            <Link href="/products" className="hover:text-primary">
              Sản phẩm
            </Link>
          </nav>
          <AccountMenu />
        </div>
      </header>
      <main className="mx-auto w-full max-w-6xl flex-1 px-4 py-8">{children}</main>
      <footer className="border-t border-border py-6 text-center text-xs text-muted-foreground">© Cửa hàng</footer>
    </>
  );
}
