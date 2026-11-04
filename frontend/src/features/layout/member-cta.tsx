"use client";

import { ArrowRight } from "lucide-react";
import Link from "next/link";
import { Button } from "@/components/ui/button";
import { useSession } from "@/features/auth/session-context";

// Dải thành viên ở footer: khách chưa đăng nhập được mời đăng nhập / đăng ký, đã đăng nhập thì dẫn về tài khoản.
// Là component client để footer (dùng chung, prerender được) không phải đọc phiên trên server.
export function MemberCta() {
  const { user } = useSession();
  return (
    <div className="mx-auto flex max-w-7xl flex-col items-start justify-between gap-6 px-4 py-10 md:flex-row md:items-center">
      <div className="space-y-2">
        <p className="eyebrow text-accent-foreground/70">Thành viên</p>
        <p className="display max-w-xl text-3xl md:text-4xl">
          {user
            ? `Chào ${user.userName}, xem đơn hàng và ưu đãi của bạn.`
            : "Tạo tài khoản, nhận ưu đãi và tích điểm mỗi đơn."}
        </p>
      </div>
      <Button asChild size="lg">
        <Link href={user ? "/account" : "/register"}>
          {user ? "Tài khoản của tôi" : "Đăng ký thành viên"} <ArrowRight />
        </Link>
      </Button>
    </div>
  );
}
