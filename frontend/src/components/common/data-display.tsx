import { PackageOpen } from "lucide-react";
import { Badge, type Tone } from "@/components/ui/feedback";
import { cn } from "@/lib/cn";
import { formatMoney } from "@/lib/format";

// Mảnh hiển thị dữ liệu dùng chung: tiền, trạng thái, danh sách rỗng, tiêu đề trang.

export function Money({
  amount,
  currency = "VND",
  original,
  className,
}: {
  amount: number | null | undefined;
  currency?: string;
  // Giá gốc (gạch ngang) khi đang giảm giá
  original?: number | null;
  className?: string;
}) {
  const discounted =
    original !== null && original !== undefined && amount !== null && amount !== undefined && original > amount;
  return (
    <span className={cn("inline-flex items-baseline gap-2", className)}>
      <span className={cn("font-semibold tabular-nums", discounted && "text-danger")}>
        {formatMoney(amount, currency)}
      </span>
      {discounted ? (
        <s className="text-sm text-muted-foreground tabular-nums">{formatMoney(original, currency)}</s>
      ) : null}
    </span>
  );
}

// Bảng trạng thái → nhãn + màu khai báo một lần mỗi enum (vd. trạng thái đơn), mọi màn hình dùng chung
export type StatusMap<T extends string | number> = Record<T, { label: string; tone: Tone }>;

export function StatusBadge<T extends string | number>({ value, map }: { value: T; map: StatusMap<T> }) {
  const entry = map[value];
  return <Badge tone={entry?.tone ?? "neutral"}>{entry?.label ?? String(value)}</Badge>;
}

export function EmptyState({
  title,
  description,
  action,
  icon: Icon = PackageOpen,
  className,
}: {
  title: string;
  description?: string;
  action?: React.ReactNode;
  icon?: React.ComponentType<{ className?: string }>;
  className?: string;
}) {
  return (
    <div
      className={cn(
        "flex flex-col items-center gap-3 rounded-lg border border-dashed border-border p-10 text-center",
        className,
      )}
    >
      <Icon className="size-10 text-muted-foreground" />
      <div className="space-y-1">
        <p className="font-medium">{title}</p>
        {description ? <p className="text-sm text-muted-foreground">{description}</p> : null}
      </div>
      {action}
    </div>
  );
}

export function PageHeader({
  title,
  description,
  actions,
  className,
}: {
  title: string;
  description?: string;
  actions?: React.ReactNode;
  className?: string;
}) {
  return (
    <div className={cn("flex flex-wrap items-end justify-between gap-4", className)}>
      <div className="space-y-1">
        <h1 className="text-2xl font-semibold tracking-tight">{title}</h1>
        {description ? <p className="text-sm text-muted-foreground">{description}</p> : null}
      </div>
      {actions ? <div className="flex gap-2">{actions}</div> : null}
    </div>
  );
}
