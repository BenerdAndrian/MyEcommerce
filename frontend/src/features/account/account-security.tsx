"use client";

import { zodResolver } from "@hookform/resolvers/zod";
import { useState } from "react";
import { FormProvider, useForm } from "react-hook-form";
import { z } from "zod";
import { FormField } from "@/components/common/form-field";
import { Button } from "@/components/ui/button";
import { Alert, Badge, Skeleton } from "@/components/ui/feedback";
import { Input } from "@/components/ui/input";
import { changePassword, useRequestEmailChange, useResendVerification } from "@/features/auth/account-security-api";
import { NEW_PASSWORD_FIELDS, PASSWORD_HINT, PASSWORDS_MATCH } from "@/features/auth/password-rules";
import { useSession } from "@/features/auth/session-context";
import { errorMessage } from "@/lib/api/errors";
import { applyServerErrors } from "@/lib/forms";
import { AccountDeletion } from "./account-deletion";
import { useProfile } from "./profile-api";

// Trang bảo mật tài khoản: xác thực email, đổi email, đổi mật khẩu, xóa tài khoản
export function AccountSecurity() {
  const profile = useProfile();

  if (profile.isPending) return <Skeleton className="h-64" />;
  if (profile.isError) return <Alert tone="danger" title={errorMessage(profile.error)} />;

  const me = profile.data;
  return (
    <div className="space-y-6">
      <header className="space-y-2">
        <p className="eyebrow">Tài khoản</p>
        <h1 className="display text-4xl">Bảo mật</h1>
      </header>
      <EmailSection email={me.email} confirmed={Boolean(me.emailConfirmedAt)} />
      <ChangePasswordSection />
      <AccountDeletion />
    </div>
  );
}

function Section({ title, children }: { title: string; children: React.ReactNode }) {
  return (
    <section className="space-y-4 rounded-2xl border border-border bg-card p-5">
      <p className="eyebrow">{title}</p>
      {children}
    </section>
  );
}

// Email hiện tại + gửi lại liên kết xác thực + form đổi email
function EmailSection({ email, confirmed }: { email: string | null; confirmed: boolean }) {
  const resend = useResendVerification();
  const [changing, setChanging] = useState(false);

  return (
    <Section title="Email">
      <div className="flex flex-wrap items-center gap-3 text-sm">
        <span className="font-semibold">{email ?? "Chưa có email"}</span>
        {email ? (
          confirmed ? (
            <Badge tone="success">Đã xác thực</Badge>
          ) : (
            <Badge tone="warning">Chưa xác thực</Badge>
          )
        ) : null}
      </div>

      {email && !confirmed ? (
        resend.isSuccess ? (
          <Alert tone="success" title={`Đã gửi liên kết xác thực tới ${email}.`}>
            Liên kết cũ (nếu có) không còn dùng được.
          </Alert>
        ) : (
          <div className="space-y-2">
            {resend.isError ? <Alert tone="danger" title={errorMessage(resend.error)} /> : null}
            <Button variant="outline" size="sm" loading={resend.isPending} onClick={() => resend.mutate()}>
              Gửi lại email xác thực
            </Button>
          </div>
        )
      ) : null}

      {changing ? (
        <ChangeEmailForm onClose={() => setChanging(false)} />
      ) : (
        <Button variant="link" className="px-0" onClick={() => setChanging(true)}>
          Đổi email
        </Button>
      )}
    </Section>
  );
}

const emailSchema = z.object({
  newEmail: z.string().trim().min(1, "Vui lòng nhập email mới.").email("Email không hợp lệ.").max(100),
  currentPassword: z.string().min(1, "Vui lòng nhập mật khẩu hiện tại."),
});
type EmailValues = z.infer<typeof emailSchema>;

// Đổi email: cần mật khẩu hiện tại; email mới chỉ có hiệu lực sau khi bấm liên kết gửi tới chính nó
function ChangeEmailForm({ onClose }: { onClose: () => void }) {
  const request = useRequestEmailChange();
  const [sentTo, setSentTo] = useState<string | null>(null);
  const [formError, setFormError] = useState<string | null>(null);
  const form = useForm<EmailValues>({
    resolver: zodResolver(emailSchema),
    defaultValues: { newEmail: "", currentPassword: "" },
  });

  if (sentTo) {
    return (
      <Alert tone="info" title={`Đã gửi liên kết xác nhận tới ${sentTo}.`}>
        Email của tài khoản chỉ đổi sau khi bạn bấm liên kết đó. Email hiện tại cũng nhận được liên kết hủy nếu
        bạn không yêu cầu.
      </Alert>
    );
  }

  const onSubmit = form.handleSubmit(async (values) => {
    setFormError(null);
    try {
      await request.mutateAsync(values);
      setSentTo(values.newEmail);
    } catch (error) {
      if (!applyServerErrors(error, form.setError)) setFormError(errorMessage(error));
    }
  });

  return (
    <FormProvider {...form}>
      <form onSubmit={onSubmit} className="max-w-sm space-y-4" noValidate>
        {formError ? <Alert tone="danger" title={formError} /> : null}
        <FormField<EmailValues> name="newEmail" label="Email mới" required>
          <Input type="email" autoComplete="email" autoFocus />
        </FormField>
        <FormField<EmailValues> name="currentPassword" label="Mật khẩu hiện tại" required>
          <Input type="password" autoComplete="current-password" />
        </FormField>
        <div className="flex gap-2">
          <Button type="submit" loading={form.formState.isSubmitting}>
            Gửi liên kết xác nhận
          </Button>
          <Button type="button" variant="ghost" onClick={onClose}>
            Hủy
          </Button>
        </div>
      </form>
    </FormProvider>
  );
}

const passwordSchema = z
  .object({ currentPassword: z.string().min(1, "Vui lòng nhập mật khẩu hiện tại."), ...NEW_PASSWORD_FIELDS })
  .refine(...PASSWORDS_MATCH)
  .refine((values) => values.newPassword !== values.currentPassword, {
  path: ["newPassword"],
  message: "Mật khẩu mới phải khác mật khẩu hiện tại.",
});
type PasswordValues = z.infer<typeof passwordSchema>;

// Đổi mật khẩu: backend làm mọi phiên cũ (kể cả phiên này) hết hiệu lực →
// đăng nhập lại ngay bằng mật khẩu mới để khách không bị đá ra ngoài
function ChangePasswordSection() {
  const { user, login } = useSession();
  const [notice, setNotice] = useState<string | null>(null);
  const [formError, setFormError] = useState<string | null>(null);
  const form = useForm<PasswordValues>({
    resolver: zodResolver(passwordSchema),
    defaultValues: { currentPassword: "", newPassword: "", confirmPassword: "" },
  });

  const onSubmit = form.handleSubmit(async ({ currentPassword, newPassword }) => {
    setFormError(null);
    setNotice(null);
    try {
      await changePassword(currentPassword, newPassword);
    } catch (error) {
      if (!applyServerErrors(error, form.setError)) setFormError(errorMessage(error));
      return;
    }
    form.reset();
    try {
      if (user) await login({ username: user.userName, password: newPassword });
      setNotice("Đã đổi mật khẩu. Các thiết bị khác đã bị đăng xuất.");
    } catch {
      setNotice("Đã đổi mật khẩu. Hãy đăng nhập lại bằng mật khẩu mới.");
    }
  });

  return (
    <Section title="Đổi mật khẩu">
      <FormProvider {...form}>
        <form onSubmit={onSubmit} className="max-w-sm space-y-4" noValidate>
          {formError ? <Alert tone="danger" title={formError} /> : null}
          {notice ? <Alert tone="success" title={notice} /> : null}
          <FormField<PasswordValues> name="currentPassword" label="Mật khẩu hiện tại" required>
            <Input type="password" autoComplete="current-password" />
          </FormField>
          <FormField<PasswordValues> name="newPassword" label="Mật khẩu mới" hint={PASSWORD_HINT} required>
            <Input type="password" autoComplete="new-password" />
          </FormField>
          <FormField<PasswordValues> name="confirmPassword" label="Nhập lại mật khẩu mới" required>
            <Input type="password" autoComplete="new-password" />
          </FormField>
          <Button type="submit" loading={form.formState.isSubmitting}>
            Đổi mật khẩu
          </Button>
        </form>
      </FormProvider>
    </Section>
  );
}
