import { ArrowLeft, PackageCheck, RotateCcw, ShieldCheck } from "lucide-react";
import type { Metadata } from "next";
import Link from "next/link";
import { Suspense } from "react";
import { LoginForm } from "@/features/auth/login-form";
import { shopName } from "@/lib/shop";

export const metadata: Metadata = { title: "Đăng nhập" };

const BENEFITS = [
  { icon: PackageCheck, text: "Theo dõi đơn hàng và vận chuyển" },
  { icon: RotateCcw, text: "Gửi yêu cầu đổi trả, xem hoàn tiền" },
  { icon: ShieldCheck, text: "Thanh toán an toàn qua VNPay" },
] as const;

// searchParams là dữ liệu lúc request → đọc trong Suspense, khung trang vẫn prerender được
async function LoginFormWithNext({ searchParams }: { searchParams: Promise<{ next?: string }> }) {
  const { next } = await searchParams;
  return <LoginForm next={next} />;
}

// Trang đăng nhập chia đôi: khối tối giới thiệu lợi ích (ẩn trên điện thoại) + form trên nền sáng
export default function LoginPage({ searchParams }: PageProps<"/login">) {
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
            <p className="eyebrow">Chào mừng trở lại</p>
            <h1 className="display text-4xl">Đăng nhập</h1>
            <p className="text-sm text-muted-foreground">Đăng nhập để mua hàng, theo dõi đơn và đổi trả.</p>
          </div>
          <Suspense fallback={<LoginForm />}>
            <LoginFormWithNext searchParams={searchParams as Promise<{ next?: string }>} />
          </Suspense>
        </div>
      </section>
    </main>
  );
}
