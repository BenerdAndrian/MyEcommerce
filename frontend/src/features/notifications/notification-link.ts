// Thông báo mang `data` (JSON) từ backend: entityType + id. Đường dẫn `link` của backend không khớp route frontend,
// nên route được dựng ở đây theo entityType — một chỗ, có test.
export type NotificationData = {
  entityType?: string;
  entityId?: number;
  orderId?: number;
  productId?: number;
  replyId?: number;
};

export function parseNotificationData(raw: string | null | undefined): NotificationData {
  if (!raw) return {};
  try {
    const value = JSON.parse(raw) as unknown;
    return value && typeof value === "object" ? (value as NotificationData) : {};
  } catch {
    return {};
  }
}

// staff = Admin / kho / kế toán: thông báo nghiệp vụ dẫn vào khu quản trị
export function notificationHref(data: NotificationData, staff: boolean): string | null {
  const { entityType, entityId, orderId, productId } = data;
  switch (entityType) {
    case "order":
    case "payment":
      return (orderId ?? entityId) ? (staff ? `/admin/orders/${orderId ?? entityId}` : `/account/orders/${orderId ?? entityId}`) : null;
    case "cancelRequest":
    case "paymentRefund":
      return orderId ? (staff ? `/admin/orders/${orderId}` : `/account/orders/${orderId}`) : null;
    case "afterSale":
      return entityId ? (staff ? `/admin/after-sales/${entityId}` : `/account/returns/${entityId}`) : null;
    case "comment":
      return productId ? `/products/${productId}#reviews-heading` : null;
    case "membership":
      return "/account/loyalty";
    case "packing":
      return entityId ? `/admin/orders/${entityId}` : null;
    case "salesInvoice":
      return entityId ? `/admin/sales-invoices/${entityId}` : null;
    default:
      return null;
  }
}
