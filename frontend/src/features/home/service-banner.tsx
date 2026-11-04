import { PackageCheck, RotateCcw, ShieldCheck } from "lucide-react";
import Link from "next/link";
import { Button } from "@/components/ui/button";

// Các bước sau khi đặt hàng mà hệ thống hỗ trợ thật: thanh toán VNPay, theo dõi vận chuyển, đổi trả / hoàn tiền
const STEPS = [
  { icon: ShieldCheck, title: "Thanh toán an toàn", text: "Xác nhận qua VNPay, không lưu thông tin thẻ." },
  { icon: PackageCheck, title: "Theo dõi từng bước", text: "Đóng gói, bàn giao, đang giao, đã giao: cập nhật ngay." },
  { icon: RotateCcw, title: "Đổi trả minh bạch", text: "Gửi yêu cầu, theo dõi kiểm hàng và hoàn tiền trong đơn." },
] as const;

// Khối tối nhấn mạnh trải nghiệm sau mua hàng
export function ServiceBanner() {
  return (
    <section className="mx-auto max-w-7xl px-4">
      <div className="grid grid-cols-1 overflow-hidden rounded-3xl bg-ink text-ink-foreground lg:grid-cols-[1.1fr_1fr]">
        <div className="space-y-6 p-8 md:p-12">
          <p className="eyebrow text-accent">Sau khi đặt hàng</p>
          <h2 className="display text-4xl md:text-5xl">
            Mua xong
            <br />
            <span className="text-accent">vẫn yên tâm.</span>
          </h2>
          <p className="max-w-md text-sm text-ink-foreground/70">
            Mọi bước của đơn hàng đều hiện trong tài khoản: từ lúc thanh toán tới khi nhận hàng, đổi trả hay hoàn tiền.
          </p>
          <Button asChild variant="accent" size="lg">
            <Link href="/account/orders">Xem đơn hàng của tôi</Link>
          </Button>
        </div>
        <ul className="grid gap-px bg-ink-foreground/10">
          {STEPS.map(({ icon: Icon, title, text }) => (
            <li key={title} className="flex gap-4 bg-ink p-6 md:p-8">
              <span className="flex size-11 shrink-0 items-center justify-center rounded-full bg-accent text-accent-foreground">
                <Icon className="size-5" />
              </span>
              <div className="space-y-1">
                <p className="font-semibold">{title}</p>
                <p className="text-sm text-ink-foreground/60">{text}</p>
              </div>
            </li>
          ))}
        </ul>
      </div>
    </section>
  );
}
