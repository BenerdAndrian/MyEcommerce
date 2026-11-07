import { InvoiceAdjustmentKind, type IssuedInvoice } from "./invoice-api";

// Hóa đơn điều chỉnh / thay thế của hóa đơn đơn hàng (khách xem): nhãn + tổng còn lại sau các lần điều chỉnh giảm.
export function adjustmentLabel(kind: number): string {
  return kind === InvoiceAdjustmentKind.Replacement ? "Hóa đơn thay thế" : "Hóa đơn điều chỉnh giảm";
}

// Tổng hiệu lực = hóa đơn gốc + các hóa đơn điều chỉnh (số âm). Có hóa đơn thay thế thì lấy bản thay thế mới nhất làm gốc.
// null = không có điều chỉnh nào (không cần hiện dòng "sau điều chỉnh").
export function totalAfterAdjustments(invoice: Pick<IssuedInvoice, "totalAmount" | "adjustments">): number | null {
  const adjustments = invoice.adjustments ?? [];
  if (adjustments.length === 0) return null;
  const replacements = adjustments.filter((x) => x.kind === InvoiceAdjustmentKind.Replacement);
  const base = replacements.length ? replacements[replacements.length - 1].totalAmount : invoice.totalAmount;
  return adjustments
    .filter((x) => x.kind === InvoiceAdjustmentKind.Adjustment)
    .reduce((sum, x) => sum + x.totalAmount, base);
}
