import { cva, type VariantProps } from "class-variance-authority";
import { CircleAlert, CircleCheck, Info, TriangleAlert } from "lucide-react";
import { cn } from "@/lib/cn";

// Nhãn (Badge), hộp thông báo (Alert), khung chờ (Skeleton): các mảnh phản hồi trạng thái dùng chung.

export const badgeVariants = cva(
  "inline-flex items-center gap-1 whitespace-nowrap rounded-full px-2.5 py-0.5 text-[0.6875rem] font-semibold uppercase tracking-wide",
  {
    variants: {
      tone: {
        neutral: "bg-muted text-foreground",
        // Xanh chanh: nhãn nổi bật (mới, bán chạy)
        accent: "bg-accent text-accent-foreground",
        ink: "bg-ink text-ink-foreground",
        info: "bg-info/15 text-info",
        success: "bg-success/15 text-success",
        warning: "bg-warning/15 text-warning",
        danger: "bg-danger/15 text-danger",
      },
    },
    defaultVariants: { tone: "neutral" },
  },
);

export type Tone = NonNullable<VariantProps<typeof badgeVariants>["tone"]>;

export function Badge({
  className,
  tone,
  ...props
}: React.ComponentProps<"span"> & VariantProps<typeof badgeVariants>) {
  return <span className={cn(badgeVariants({ tone }), className)} {...props} />;
}

const alertIcons = { info: Info, success: CircleCheck, warning: TriangleAlert, danger: CircleAlert } as const;
// Class phải viết đầy đủ (Tailwind không nhận class ghép chuỗi lúc chạy)
const alertTones = {
  info: { box: "border-info/30 bg-info/10", icon: "text-info" },
  success: { box: "border-success/30 bg-success/10", icon: "text-success" },
  warning: { box: "border-warning/30 bg-warning/10", icon: "text-warning" },
  danger: { box: "border-danger/30 bg-danger/10", icon: "text-danger" },
} as const;

export function Alert({
  tone = "info",
  title,
  children,
  className,
}: {
  tone?: keyof typeof alertIcons;
  title?: string;
  children?: React.ReactNode;
  className?: string;
}) {
  const Icon = alertIcons[tone];
  return (
    <div
      role={tone === "danger" ? "alert" : "status"}
      className={cn("flex gap-3 rounded-xl border p-3 text-sm", alertTones[tone].box, className)}
    >
      <Icon className={cn("mt-0.5 size-4 shrink-0", alertTones[tone].icon)} aria-hidden />
      <div className="space-y-1">
        {title ? <p className="font-medium">{title}</p> : null}
        {children ? <div className="text-muted-foreground">{children}</div> : null}
      </div>
    </div>
  );
}

export function Skeleton({ className, ...props }: React.ComponentProps<"div">) {
  return <div className={cn("animate-pulse rounded-xl bg-muted", className)} aria-hidden {...props} />;
}
