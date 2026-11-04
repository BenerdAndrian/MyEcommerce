"use client";

import { zodResolver } from "@hookform/resolvers/zod";
import Link from "next/link";
import { useState } from "react";
import { FormProvider, useForm } from "react-hook-form";
import { z } from "zod";
import { FormField } from "@/components/common/form-field";
import { Button } from "@/components/ui/button";
import { Alert } from "@/components/ui/feedback";
import { Input } from "@/components/ui/input";
import { errorMessage } from "@/lib/api/errors";
import { applyServerErrors } from "@/lib/forms";
import { requestPasswordReset } from "./account-security-api";

const schema = z.object({
  email: z.string().trim().min(1, "Vui lòng nhập email.").email("Email không hợp lệ."),
});
type ForgotValues = z.infer<typeof schema>;

// Quên mật khẩu: gửi email chứa liên kết /reset-password?token=…
// Thông báo giống nhau dù email có tài khoản hay không (backend cũng vậy) → không dò được email đã đăng ký.
export function ForgotPasswordForm() {
  const [sentTo, setSentTo] = useState<string | null>(null);
  const [formError, setFormError] = useState<string | null>(null);
  const form = useForm<ForgotValues>({ resolver: zodResolver(schema), defaultValues: { email: "" } });

  const onSubmit = form.handleSubmit(async ({ email }) => {
    setFormError(null);
    try {
      await requestPasswordReset(email);
      setSentTo(email);
    } catch (error) {
      if (!applyServerErrors(error, form.setError)) setFormError(errorMessage(error));
    }
  });

  if (sentTo) {
    return (
      <div className="space-y-4">
        <Alert tone="success" title="Đã gửi yêu cầu.">
          Nếu {sentTo} thuộc một tài khoản, bạn sẽ nhận được email kèm liên kết đặt lại mật khẩu. Kiểm tra cả thư rác.
        </Alert>
        <Button variant="outline" className="w-full" onClick={() => setSentTo(null)}>
          Gửi lại
        </Button>
        <BackToLogin />
      </div>
    );
  }

  return (
    <FormProvider {...form}>
      <form onSubmit={onSubmit} className="space-y-4" noValidate>
        {formError ? <Alert tone="danger" title={formError} /> : null}
        <FormField<ForgotValues> name="email" label="Email đã đăng ký" required>
          <Input type="email" autoComplete="email" autoFocus />
        </FormField>
        <Button type="submit" className="w-full" loading={form.formState.isSubmitting}>
          Gửi liên kết đặt lại
        </Button>
        <BackToLogin />
      </form>
    </FormProvider>
  );
}

export function BackToLogin() {
  return (
    <p className="text-center text-sm">
      <Link href="/login" className="font-semibold underline-offset-4 hover:underline">
        Quay lại đăng nhập
      </Link>
    </p>
  );
}
