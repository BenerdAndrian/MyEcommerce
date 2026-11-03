import { cloneElement, isValidElement, type ReactElement, type ReactNode, type Ref } from "react";
import { cn } from "@/lib/cn";

type SlotProps = React.HTMLAttributes<HTMLElement> & {
  ref?: Ref<HTMLElement>;
  children?: ReactNode;
  [prop: string]: unknown;
};

// Slot: gộp props (className, sự kiện, ref…) vào phần tử con duy nhất thay vì bọc thêm một thẻ.
// Dùng cho `asChild` (vd. <Button asChild><Link href="/">…</Link></Button>) và FormField (gắn register vào ô nhập).
// Props của con thắng props truyền vào (trừ className: được ghép).
export function Slot({ children, className, ...props }: SlotProps) {
  if (!isValidElement(children)) return null;
  const child = children as ReactElement<Record<string, unknown> & { className?: string }>;
  return cloneElement(child, {
    ...props,
    ...child.props,
    className: cn(className, child.props.className),
  });
}
