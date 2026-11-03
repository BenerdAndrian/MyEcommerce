import "server-only";
import { z } from "zod";

// Cấu hình phía server, kiểm một lần. Thiếu / sai → lỗi rõ ràng ngay request đầu (fail closed).
const schema = z.object({
  BACKEND_URL: z.url(),
  APP_ORIGIN: z.url(),
  NODE_ENV: z.enum(["development", "test", "production"]).default("development"),
});

let cached: z.infer<typeof schema> | undefined;

export function serverEnv() {
  if (!cached) {
    const parsed = schema.safeParse(process.env);
    if (!parsed.success) {
      throw new Error(`Invalid server environment: ${z.prettifyError(parsed.error)}`);
    }
    cached = parsed.data;
  }
  return cached;
}
