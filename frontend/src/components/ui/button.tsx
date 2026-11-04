import { cva, type VariantProps } from "class-variance-authority";
import { Slot } from "./slot";
import { Spinner } from "./spinner";
import { cn } from "@/lib/cn";

// Nút dùng chung. Biến thể (variant) + kích thước (size) khai báo một chỗ bằng cva; thêm kiểu mới = thêm một dòng.
// `asChild`: dùng style của nút cho phần tử con (vd. <Link>) mà không lồng <button><a>.
export const buttonVariants = cva(
  "inline-flex items-center justify-center gap-2 whitespace-nowrap rounded-full text-sm font-semibold transition-colors " +
    "focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-offset-2 ring-offset-background " +
    "disabled:pointer-events-none disabled:opacity-50 [&_svg]:size-4 [&_svg]:shrink-0",
  {
    variants: {
      variant: {
        // Nút chính: đen; accent: xanh chanh (nổi bật trên nền tối); light: trắng (trên ảnh / nền tối)
        primary: "bg-primary text-primary-foreground hover:bg-primary/85",
        accent: "bg-accent text-accent-foreground hover:bg-accent/85",
        light: "bg-card text-foreground hover:bg-muted",
        secondary: "bg-secondary text-secondary-foreground hover:bg-secondary/80",
        outline: "border border-foreground/20 bg-transparent hover:border-foreground hover:bg-card",
        ghost: "hover:bg-muted",
        danger: "bg-danger text-danger-foreground hover:bg-danger/90",
        link: "rounded-none px-0 text-foreground underline-offset-4 hover:underline",
      },
      size: {
        sm: "h-8 px-4 text-xs",
        md: "h-10 px-5",
        lg: "h-12 px-7 text-base",
        icon: "size-10",
      },
    },
    defaultVariants: { variant: "primary", size: "md" },
  },
);

export type ButtonProps = React.ComponentProps<"button"> &
  VariantProps<typeof buttonVariants> & {
    asChild?: boolean;
    loading?: boolean;
  };

export function Button({ className, variant, size, asChild, loading, disabled, children, ...props }: ButtonProps) {
  const classes = cn(buttonVariants({ variant, size }), className);
  // asChild: Slot cần đúng MỘT phần tử con, nên không chèn spinner hay phần tử nào khác vào
  if (asChild) {
    return (
      <Slot className={classes} {...props}>
        {children}
      </Slot>
    );
  }
  return (
    <button className={classes} disabled={disabled || loading} aria-busy={loading || undefined} {...props}>
      {loading ? <Spinner /> : null}
      {/* Nút chỉ có biểu tượng: khi đang chờ chỉ hiện vòng xoay, không chen hai biểu tượng */}
      {loading && size === "icon" ? null : children}
    </button>
  );
}
