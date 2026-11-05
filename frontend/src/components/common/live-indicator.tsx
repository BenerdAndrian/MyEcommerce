import { cn } from "@/lib/cn";

// Chấm đỏ nhạt nhấp nháy: khung đang tự cập nhật (hỏi lại backend định kỳ). Chỉ hiện khi dữ liệu thật sự đang được làm
// mới; người bật "giảm chuyển động" thấy chấm đứng yên. `title` = giải thích khi rê chuột / trình đọc màn hình.
export function LiveIndicator({
  label = "Trực tiếp",
  title,
  className,
}: {
  label?: string;
  title: string;
  className?: string;
}) {
  return (
    <span
      role="status"
      title={title}
      aria-label={`${label}: ${title}`}
      className={cn("inline-flex items-center gap-1.5 text-xs font-medium text-danger/80", className)}
    >
      <span className="relative flex size-2.5" aria-hidden>
        <span className="absolute inline-flex size-full rounded-full bg-danger/50 motion-safe:animate-ping" />
        <span className="relative inline-flex size-2.5 rounded-full bg-danger/60" />
      </span>
      {label}
    </span>
  );
}
