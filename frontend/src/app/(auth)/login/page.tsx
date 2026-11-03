import type { Metadata } from "next";
import Link from "next/link";
import { Suspense } from "react";
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card";
import { LoginForm } from "@/features/auth/login-form";

export const metadata: Metadata = { title: "Đăng nhập" };

// searchParams là dữ liệu lúc request → đọc trong Suspense, khung trang vẫn prerender được
async function LoginFormWithNext({ searchParams }: { searchParams: Promise<{ next?: string }> }) {
  const { next } = await searchParams;
  return <LoginForm next={next} />;
}

export default function LoginPage({ searchParams }: PageProps<"/login">) {
  return (
    <main className="flex flex-1 items-center justify-center px-4 py-12">
      <Card className="w-full max-w-sm">
        <CardHeader>
          <CardTitle>Đăng nhập</CardTitle>
          <CardDescription>Đăng nhập để mua hàng và theo dõi đơn.</CardDescription>
        </CardHeader>
        <CardContent className="space-y-4">
          <Suspense fallback={<LoginForm />}>
            <LoginFormWithNext searchParams={searchParams as Promise<{ next?: string }>} />
          </Suspense>
          <p className="text-center text-sm text-muted-foreground">
            <Link href="/" className="hover:underline">
              ← Về trang chủ
            </Link>
          </p>
        </CardContent>
      </Card>
    </main>
  );
}
