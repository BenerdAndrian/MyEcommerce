// Bản demo: luôn báo rõ không bán hàng thật, thanh toán chỉ là sandbox (bật bằng NEXT_PUBLIC_DEMO_MODE=true)
export function DemoBanner() {
  if (process.env.NEXT_PUBLIC_DEMO_MODE !== "true") return null;
  return (
    <div role="note" className="bg-accent px-4 py-1.5 text-center text-xs font-semibold text-accent-foreground">
      Bản demo — không bán hàng thật. Thanh toán dùng môi trường thử nghiệm (thẻ test), không trừ tiền.
    </div>
  );
}
