import createClient, { type Middleware } from "openapi-fetch";
import { toApiError } from "./errors";
import type { components, paths } from "./schema";

// Client có kiểu cho trình duyệt: mọi đường dẫn / tham số / kết quả lấy từ OpenAPI của backend (sai tên field → lỗi lúc build).
// Đi qua BFF (/bff) nên không cần token ở đây.
export const api = createClient<paths>({ baseUrl: "/bff" });

// Lỗi HTTP → ném ApiError (một dạng lỗi cho toàn app), để TanStack Query / form xử lý thống nhất
const throwOnError: Middleware = {
  async onResponse({ response }) {
    if (response.ok) return undefined;
    const body = await response
      .clone()
      .json()
      .catch(() => null);
    throw toApiError(response.status, body);
  },
};
api.use(throwOnError);

export type Schemas = components["schemas"];
