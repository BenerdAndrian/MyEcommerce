import { LoaderCircle } from "lucide-react";
import { cn } from "@/lib/cn";

export function Spinner({ className, label = "Đang tải" }: { className?: string; label?: string }) {
  return <LoaderCircle className={cn("size-4 animate-spin", className)} role="status" aria-label={label} />;
}
