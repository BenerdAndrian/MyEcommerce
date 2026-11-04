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
import { resetPassword } from "./account-security-api";
import { BackToLogin } from "./forgot-password-form";
import { NEW_PASSWORD_FIELDS, PASSWORD_HINT, PASSWORDS_MATCH } from "./password-rules";

const schema = z.object(NEW_PASSWORD_FIELDS).refine(...PASSWORDS_MATCH);
type ResetValues = z.infer<typeof schema>;

// Đặt mật khẩu mới từ liên kết trong email (token dùng một lần, có hạn).
// Xong → mọi phiên cũ hết hiệu lực, khách đăng nhập lại bằng mật khẩu mới.
export function ResetPasswordForm({ token }: { token?: string }) {
  const [done, setDone] = useState(false);
  const [formError, setFormError] = useState<string | null>(null);
  const form = useForm<ResetValues>({
    resolver: zodResolver(schema),
    defaultValues: { newPassword: "", confirmPassword: "" },
  });

  if (!token) return <InvalidLink />;

  if (done) {
    return (
      <div className="space-y-4">
        <Alert tone="success" title="Đã đặt lại mật khẩu.">
          Các phiên đăng nhập cũ đã bị đăng xuất. Hãy đăng nhập bằng mật khẩu mới.
        </Alert>
        <Button asChild className="w-full">
          <Link href="/login">Đăng nhập</Link>
        </Button>
      </div>
    );
  }

  const onSubmit = form.handleSubmit(async ({ newPassword }) => {
    setFormError(null);
    try {
      await resetPassword(token, newPassword);
      setDone(true);
    } catch (error) {
      if (!applyServerErrors(error, form.setError)) setFormError(errorMessage(error));
    }
  });

  return (
    <FormProvider {...form}>
      <form onSubmit={onSubmit} className="space-y-4" noValidate>
        {formError ? (
          <Alert tone="danger" title={formError}>
            <Link href="/forgot-password" className="font-semibold underline-offset-4 hover:underline">
              Gửi lại liên kết mới
            </Link>
          </Alert>
        ) : null}
        <FormField<ResetValues> name="newPassword" label="Mật khẩu mới" hint={PASSWORD_HINT} required>
          <Input type="password" autoComplete="new-password" autoFocus />
        </FormField>
        <FormField<ResetValues> name="confirmPassword" label="Nhập lại mật khẩu mới" required>
          <Input type="password" autoComplete="new-password" />
        </FormField>
        <Button type="submit" className="w-full" loading={form.formState.isSubmitting}>
          Đặt lại mật khẩu
        </Button>
        <BackToLogin />
      </form>
    </FormProvider>
  );
}

function InvalidLink() {
  return (
    <div className="space-y-4">
      <Alert tone="danger" title="Liên kết không hợp lệ.">
        Liên kết thiếu mã xác nhận. Hãy mở lại liên kết trong email hoặc yêu cầu liên kết mới.
      </Alert>
      <Button asChild className="w-full">
        <Link href="/forgot-password">Yêu cầu liên kết mới</Link>
      </Button>
    </div>
  );
}
