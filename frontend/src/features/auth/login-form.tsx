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
import { isStaff } from "@/lib/auth/roles";
import { applyServerErrors } from "@/lib/forms";
import { safeNextPath } from "@/lib/navigation";
import { useSession } from "./session-context";

const schema = z.object({
  username: z.string().trim().min(1, "Vui lòng nhập tên đăng nhập.").max(100),
  password: z.string().min(1, "Vui lòng nhập mật khẩu."),
});
type LoginValues = z.infer<typeof schema>;

export function LoginForm({ next }: { next?: string }) {
  const router = useRouter();
  const { login } = useSession();
  const [formError, setFormError] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const form = useForm<LoginValues>({ resolver: zodResolver(schema), defaultValues: { username: "", password: "" } });

  const onSubmit = form.handleSubmit(async (values) => {
    setFormError(null);
    try {
      const result = await login(values);
      if (result.deletionRequestCancelled) {
        setNotice("Yêu cầu xóa tài khoản đang chờ của bạn đã được hủy do bạn đăng nhập lại.");
      }
      // Nhân viên mặc định vào khu quản trị, khách về trang trước đó
      router.replace(safeNextPath(next, isStaff(result.user.roles) ? "/admin" : "/"));
      router.refresh();
    } catch (error) {
      if (!applyServerErrors(error, form.setError)) setFormError(errorMessage(error));
    }
  });

  return (
    <FormProvider {...form}>
      <form onSubmit={onSubmit} className="space-y-4" noValidate>
        {formError ? <Alert tone="danger" title={formError} /> : null}
        {notice ? <Alert tone="info" title={notice} /> : null}
        <FormField<LoginValues> name="username" label="Tên đăng nhập" required>
          <Input autoComplete="username" autoFocus />
        </FormField>
        <FormField<LoginValues> name="password" label="Mật khẩu" required>
          <Input type="password" autoComplete="current-password" />
        </FormField>
        <p className="-mt-2 text-right text-sm">
          <Link href="/forgot-password" className="text-muted-foreground underline-offset-4 hover:text-foreground hover:underline">
            Quên mật khẩu?
          </Link>
        </p>
        <Button type="submit" className="w-full" loading={form.formState.isSubmitting}>
          Đăng nhập
        </Button>
        <p className="text-center text-sm text-muted-foreground">
          Chưa có tài khoản?{" "}
          <Link
            href={next ? `/register?next=${encodeURIComponent(next)}` : "/register"}
            className="font-semibold text-foreground underline-offset-4 hover:underline"
          >
            Đăng ký
          </Link>
        </p>
      </form>
    </FormProvider>
  );
}
