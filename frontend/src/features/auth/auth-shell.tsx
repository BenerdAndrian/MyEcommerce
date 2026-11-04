import { ArrowLeft, PackageCheck, RotateCcw, ShieldCheck } from "lucide-react";
import Link from "next/link";
import type { ReactNode } from "react";
import { shopName } from "@/lib/shop";

const BENEFITS = [
  { icon: PackageCheck, text: "Theo dõi đơn hàng và vận chuyển" },
  { icon: RotateCcw, text: "Gửi yêu cầu đổi trả, xem hoàn tiền" },
  { icon: ShieldCheck, text: "Thanh toán an toàn qua VNPay" },
] as const;

type AuthShellProps = { eyebrow: string; title: string; description?: string; children: ReactNode };

// Khung chung các trang tài khoản ngoài phiên (đăng nhập, đăng ký, mật khẩu, xác thực email):
// khối tối giới thiệu lợi ích (ẩn trên điện thoại) + nội dung trên nền sáng
export function AuthShell({ eyebrow, title, description, children }: AuthShellProps) {
  return (
    <main className="grid flex-1 lg:grid-cols-2">
      <section className="relative hidden flex-col justify-between overflow-hidden bg-ink p-12 text-ink-foreground lg:flex">
        <Link href="/" className="display text-2xl">
          {shopName}
        </Link>
        <div className="space-y-8">
          <h2 className="display text-6xl">
            Mua sắm
            <br />
            <span className="text-accent">dễ hơn mỗi ngày.</span>
          </h2>
          <ul className="space-y-4">
            {BENEFITS.map(({ icon: Icon, text }) => (
              <li key={text} className="flex items-center gap-3 text-sm text-ink-foreground/80">
                <span className="flex size-9 items-center justify-center rounded-full bg-accent text-accent-foreground">
                  <Icon className="size-4" />
                </span>
                {text}
              </li>
            ))}
          </ul>
        </div>
        <span
          className="display pointer-events-none absolute -bottom-16 -right-10 text-[16rem] leading-none text-ink-foreground/5"
          aria-hidden
        >
          {shopName.charAt(0)}
        </span>
      </section>

      <section className="flex items-center justify-center px-4 py-12">
        <div className="w-full max-w-sm space-y-8">
          <Link href="/" className="inline-flex items-center gap-1 text-sm text-muted-foreground hover:text-foreground">
            <ArrowLeft className="size-4" /> Về trang chủ
          </Link>
          <div className="space-y-2">
            <p className="eyebrow">{eyebrow}</p>
            <h1 className="display text-4xl">{title}</h1>
            {description ? <p className="text-sm text-muted-foreground">{description}</p> : null}
          </div>
          {children}
        </div>
      </section>
    </main>
  );
}
