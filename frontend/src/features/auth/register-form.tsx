"use client";

import { zodResolver } from "@hookform/resolvers/zod";
import Link from "next/link";
import { useRouter } from "next/navigation";
import { useState } from "react";
import { FormProvider, useForm } from "react-hook-form";
import { z } from "zod";
import { FormField } from "@/components/common/form-field";
import { Button } from "@/components/ui/button";
import { Alert } from "@/components/ui/feedback";
import { Input } from "@/components/ui/input";
import { errorMessage } from "@/lib/api/errors";
import { applyServerErrors } from "@/lib/forms";
import { safeNextPath } from "@/lib/navigation";
import { registerAccount } from "./account-security-api";
import { NEW_PASSWORD_FIELDS, PASSWORD_HINT, PASSWORDS_MATCH } from "./password-rules";
import { useSession } from "./session-context";

const schema = z
  .object({
  username: z.string().trim().min(1, "Vui lòng nhập tên đăng nhập.").max(100, "Tên đăng nhập tối đa 100 ký tự."),
  email: z.string().trim().min(1, "Vui lòng nhập email.").email("Email không hợp lệ."),
    ...NEW_PASSWORD_FIELDS,
  })
  .refine(...PASSWORDS_MATCH);
type RegisterValues = z.infer<typeof schema>;

// Đăng ký tài khoản khách → đăng nhập luôn → về trang trước đó (mặc định khu tài khoản, nơi nhắc xác thực email).
// Backend gửi email xác thực ngay khi tạo tài khoản; lỗi trùng tên / email (409) hiện ở đầu form.
export function RegisterForm({ next }: { next?: string }) {
  const router = useRouter();
  const { login } = useSession();
  const [formError, setFormError] = useState<string | null>(null);
  const form = useForm<RegisterValues>({
    resolver: zodResolver(schema),
    defaultValues: { username: "", email: "", newPassword: "", confirmPassword: "" },
  });

  const onSubmit = form.handleSubmit(async ({ username, email, newPassword }) => {
    setFormError(null);
    try {
      await registerAccount({ username, email, password: newPassword });
    } catch (error) {
      if (!applyServerErrors(error, form.setError, { password: "newPassword" })) setFormError(errorMessage(error));
      return;
    }
    try {
      await login({ username, password: newPassword });
      router.replace(safeNextPath(next, "/account"));
      router.refresh();
    } catch {
      // Tài khoản đã tạo, chỉ đăng nhập tự động lỗi → mời đăng nhập tay
      router.replace(`/login?next=${encodeURIComponent(safeNextPath(next, "/account"))}`);
    }
  });

  return (
    <FormProvider {...form}>
      <form onSubmit={onSubmit} className="space-y-4" noValidate>
        {formError ? <Alert tone="danger" title={formError} /> : null}
        <FormField<RegisterValues> name="username" label="Tên đăng nhập" required>
          <Input autoComplete="username" autoFocus />
        </FormField>
        <FormField<RegisterValues> name="email" label="Email" hint="Dùng để xác thực tài khoản và lấy lại mật khẩu." required>
          <Input type="email" autoComplete="email" />
        </FormField>
        <FormField<RegisterValues> name="newPassword" label="Mật khẩu" hint={PASSWORD_HINT} required>
          <Input type="password" autoComplete="new-password" />
        </FormField>
        <FormField<RegisterValues> name="confirmPassword" label="Nhập lại mật khẩu" required>
          <Input type="password" autoComplete="new-password" />
        </FormField>
        <Button type="submit" className="w-full" loading={form.formState.isSubmitting}>
          Tạo tài khoản
        </Button>
        <p className="text-center text-sm text-muted-foreground">
          Đã có tài khoản?{" "}
          <Link
            href={next ? `/login?next=${encodeURIComponent(next)}` : "/login"}
            className="font-semibold text-foreground underline-offset-4 hover:underline"
          >
            Đăng nhập
          </Link>
        </p>
      </form>
    </FormProvider>
  );
}
