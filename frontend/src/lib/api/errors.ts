// Một dạng lỗi duy nhất cho mọi lời gọi API.
// Backend trả 2 dạng: ExceptionMiddleware { message, traceId } và lỗi validate của ASP.NET (ProblemDetails { title, errors }).

export type FieldErrors = Record<string, string[]>;

export class ApiError extends Error {
  constructor(
    readonly status: number,
    message: string,
    readonly fieldErrors: FieldErrors = {},
    readonly traceId?: string,
  ) {
    super(message);
    this.name = "ApiError";
  }

  get isUnauthorized() {
    return this.status === 401;
  }

  get isForbidden() {
    return this.status === 403;
  }

  get isNotFound() {
    return this.status === 404;
  }

  get isConflict() {
    return this.status === 409;
  }
}

const FALLBACK_BY_STATUS: Record<number, string> = {
  400: "Dữ liệu chưa hợp lệ.",
  401: "Vui lòng đăng nhập.",
  403: "Bạn không có quyền thực hiện thao tác này.",
  404: "Không tìm thấy dữ liệu.",
  409: "Dữ liệu vừa thay đổi, vui lòng tải lại và thử lại.",
  429: "Bạn thao tác quá nhanh, vui lòng thử lại sau ít phút.",
  502: "Không kết nối được máy chủ. Vui lòng thử lại.",
};

// "Items[0].Quantity" → "items.0.quantity" để khớp tên field của react-hook-form
function toFieldPath(key: string): string {
  return key
    .replace(/\[(\d+)\]/g, ".$1")
    .split(".")
    .map((part) => (part ? part[0].toLowerCase() + part.slice(1) : part))
    .join(".")
    .replace(/^\$\./, "");
}

export function toApiError(status: number, body: unknown): ApiError {
  const data = (body && typeof body === "object" ? body : {}) as Record<string, unknown>;
  const fieldErrors: FieldErrors = {};
  if (data.errors && typeof data.errors === "object") {
    for (const [key, value] of Object.entries(data.errors as Record<string, unknown>)) {
      fieldErrors[toFieldPath(key)] = Array.isArray(value) ? value.map(String) : [String(value)];
    }
  }
  const firstFieldError = Object.values(fieldErrors)[0]?.[0];
  const message =
    (typeof data.message === "string" && data.message) ||
    firstFieldError ||
    FALLBACK_BY_STATUS[status] ||
    (status >= 500 ? "Hệ thống đang gặp sự cố, vui lòng thử lại sau." : "Đã có lỗi xảy ra.");
  return new ApiError(status, message, fieldErrors, typeof data.traceId === "string" ? data.traceId : undefined);
}

export function errorMessage(error: unknown): string {
  if (error instanceof ApiError) return error.message;
  return "Đã có lỗi xảy ra.";
}
