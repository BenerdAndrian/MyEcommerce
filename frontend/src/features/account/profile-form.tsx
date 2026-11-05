"use client";

import { zodResolver } from "@hookform/resolvers/zod";
import Link from "next/link";
import { useEffect, useRef, useState } from "react";
import { FormProvider, useForm } from "react-hook-form";
import { z } from "zod";
import { FormField } from "@/components/common/form-field";
import { Button } from "@/components/ui/button";
import { Alert, Badge, Skeleton } from "@/components/ui/feedback";
import { Input } from "@/components/ui/input";
import { errorMessage } from "@/lib/api/errors";
import { formatDateTime } from "@/lib/format";
import { applyServerErrors } from "@/lib/forms";
import { useInvoiceProfile, useSaveInvoiceProfile } from "@/features/invoices/invoice-api";
import { InvoiceBuyerForm } from "@/features/invoices/invoice-buyer-form";
import { ConfirmButton } from "@/components/common/confirm-button";
import { ProductImage } from "@/features/catalog/product-image";
import { requestPhoneCode, useAvatar, useLinkPhone, useProfile, useUpdateProfile, type Profile } from "./profile-api";
import { AVATAR_TYPES, avatarFileBlocker } from "./profile-rules";

// Hồ sơ cá nhân: họ tên sửa tự do; SĐT đổi qua mã OTP gửi tới số mới; tên đăng nhập cố định; email ở trang Bảo mật
export function ProfileForm() {
  const profile = useProfile();

  if (profile.isPending) return <Skeleton className="h-64" />;
  if (profile.isError) return <Alert tone="danger" title={errorMessage(profile.error)} />;

  return (
    <div className="space-y-6">
      <header className="space-y-2">
        <p className="eyebrow">Tài khoản</p>
        <h1 className="display text-4xl">Hồ sơ</h1>
      </header>
      <AvatarSection profile={profile.data} />
      <NameSection profile={profile.data} />
      <PhoneSection profile={profile.data} />
      <InvoiceProfileSection />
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

// Ảnh đại diện: chọn ảnh → xem trước → lưu (tải lên) hoặc bỏ; gỡ ảnh hiện tại có xác nhận
function AvatarSection({ profile }: { profile: Profile }) {
  const { upload, remove } = useAvatar();
  const input = useRef<HTMLInputElement>(null);
  const [picked, setPicked] = useState<{ file: File; preview: string } | null>(null);
  const [error, setError] = useState<string | null>(null);
  const file = picked?.file ?? null;
  const preview = picked?.preview ?? null;

  // Ảnh xem trước là object URL: thu hồi khi đổi ảnh / rời trang
  useEffect(() => () => {
    if (preview) URL.revokeObjectURL(preview);
  }, [preview]);

  const setFile = (next: File | null) => setPicked(next ? { file: next, preview: URL.createObjectURL(next) } : null);
  const choose = (selected: File | undefined) => {
    setError(null);
    if (!selected) return;
    const blocker = avatarFileBlocker(selected);
    if (blocker) return setError(blocker);
    setFile(selected);
  };
  const run = async (action: () => Promise<unknown>) => {
    setError(null);
    try {
      await action();
      setFile(null);
      if (input.current) input.current.value = "";
    } catch (e) {
      setError(errorMessage(e));
    }
  };
  const name = profile.fullName || profile.userName;

  return (
    <Section title="Ảnh đại diện">
      <div className="flex flex-wrap items-center gap-4">
        {preview ? (
          // Xem trước ảnh trên máy (blob:) — không qua next/image
          // eslint-disable-next-line @next/next/no-img-element
          <img src={preview} alt="Ảnh đại diện mới" className="size-20 rounded-full object-cover" />
        ) : (
          <ProductImage src={profile.avatarUrl} alt={`Ảnh đại diện của ${name}`} sizes="80px" className="size-20 rounded-full" />
        )}
        <div className="flex flex-wrap gap-2">
          <input
            ref={input}
            type="file"
            accept={AVATAR_TYPES.join(",")}
            className="sr-only"
            id="avatar-file"
            onChange={(e) => choose(e.target.files?.[0])}
          />
          {file ? (
            <>
              <Button loading={upload.isPending} onClick={() => file && run(() => upload.mutateAsync(file))}>
                Lưu ảnh
              </Button>
              <Button variant="ghost" disabled={upload.isPending} onClick={() => setFile(null)}>
                Hủy
              </Button>
            </>
          ) : (
            <>
              <Button variant="outline" onClick={() => input.current?.click()}>
                {profile.avatarUrl ? "Đổi ảnh" : "Chọn ảnh"}
              </Button>
              {profile.avatarUrl ? (
                <ConfirmButton
                  confirmLabel="Gỡ ảnh đại diện"
                  loading={remove.isPending}
                  onConfirm={() => run(() => remove.mutateAsync())}
                >
                  Gỡ ảnh
                </ConfirmButton>
              ) : null}
            </>
          )}
        </div>
      </div>
      <p className="text-xs text-muted-foreground">JPEG, PNG, WebP hoặc GIF, tối đa 2 MB.</p>
      {error ? <Alert tone="danger" title={error} /> : null}
      {upload.isSuccess && !file ? <Alert tone="success" title="Đã lưu ảnh đại diện." /> : null}
    </Section>
  );
}

const nameSchema = z.object({ fullName: z.string().max(100, "Họ tên tối đa 100 ký tự.") });
type NameValues = z.infer<typeof nameSchema>;

function NameSection({ profile }: { profile: Profile }) {
  const update = useUpdateProfile();
  const [formError, setFormError] = useState<string | null>(null);
  const form = useForm<NameValues>({
    resolver: zodResolver(nameSchema),
    defaultValues: { fullName: profile.fullName ?? "" },
  });

  const onSubmit = form.handleSubmit(async ({ fullName }) => {
    setFormError(null);
    try {
      const saved = await update.mutateAsync({ fullName: fullName.trim() || null });
      form.reset({ fullName: saved.fullName ?? "" });
    } catch (error) {
      if (!applyServerErrors(error, form.setError)) setFormError(errorMessage(error));
    }
  });

  return (
    <Section title="Thông tin cá nhân">
      <FormProvider {...form}>
        <form onSubmit={onSubmit} className="max-w-sm space-y-4" noValidate>
          {formError ? <Alert tone="danger" title={formError} /> : null}
          {update.isSuccess && !form.formState.isDirty ? <Alert tone="success" title="Đã lưu hồ sơ." /> : null}
          <div className="space-y-1.5 text-sm">
            <p className="text-xs font-semibold uppercase tracking-wider">Tên đăng nhập</p>
            <p>{profile.userName}</p>
          </div>
          <FormField<NameValues> name="fullName" label="Họ tên" hint="Tên hiển thị trong tài khoản và khi bạn mua tại cửa hàng. Để trống nếu không muốn.">
            <Input autoComplete="name" />
          </FormField>
          <div className="space-y-1.5 text-sm">
            <p className="text-xs font-semibold uppercase tracking-wider">Email</p>
            <p>
              {profile.email ?? "Chưa có"} ·{" "}
              <Link href="/account/security" className="font-semibold underline-offset-4 hover:underline">
                Đổi ở trang Bảo mật
              </Link>
            </p>
          </div>
          <Button type="submit" loading={form.formState.isSubmitting} disabled={!form.formState.isDirty}>
            Lưu
          </Button>
        </form>
      </FormProvider>
    </Section>
  );
}

// SĐT: nhập số → gửi mã OTP tới số đó → nhập mã → số được gắn và đánh dấu đã xác minh
function PhoneSection({ profile }: { profile: Profile }) {
  const link = useLinkPhone();
  const [editing, setEditing] = useState(false);
  const [phone, setPhone] = useState("");
  const [code, setCode] = useState("");
  const [codeExpiresAt, setCodeExpiresAt] = useState<string | null>(null);
  const [sending, setSending] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const sendCode = async () => {
    setError(null);
    setSending(true);
    try {
      const result = await requestPhoneCode(phone);
      setCodeExpiresAt(result.expiresAt);
    } catch (e) {
      setError(errorMessage(e));
    } finally {
      setSending(false);
    }
  };

  const confirm = async () => {
    setError(null);
    try {
      await link.mutateAsync({ phone, code });
      setEditing(false);
      setCodeExpiresAt(null);
      setPhone("");
      setCode("");
    } catch (e) {
      setError(errorMessage(e));
    }
  };

  return (
    <Section title="Số điện thoại">
      <div className="flex flex-wrap items-center gap-3 text-sm">
        <span className="font-semibold">{profile.phoneNumber ?? "Chưa có số điện thoại"}</span>
        {profile.phoneNumber ? (
          profile.phoneVerifiedAt ? (
            <Badge tone="success">Đã xác minh</Badge>
          ) : (
            <Badge tone="warning">Chưa xác minh</Badge>
          )
        ) : null}
      </div>
      {link.isSuccess && !editing ? <Alert tone="success" title="Đã cập nhật số điện thoại." /> : null}

      {!editing ? (
        <Button variant="outline" size="sm" onClick={() => setEditing(true)}>
          {profile.phoneNumber ? "Đổi số điện thoại" : "Thêm số điện thoại"}
        </Button>
      ) : (
        <div className="max-w-sm space-y-3">
          {error ? <Alert tone="danger" title={error} /> : null}
          <div className="flex gap-2">
            <Input
              type="tel"
              autoComplete="tel"
              aria-label="Số điện thoại mới"
              placeholder="Số điện thoại mới"
              value={phone}
              onChange={(e) => {
                setPhone(e.target.value);
                setCodeExpiresAt(null);
              }}
            />
            <Button variant="outline" loading={sending} disabled={!phone.trim()} onClick={sendCode}>
              {codeExpiresAt ? "Gửi lại mã" : "Gửi mã"}
            </Button>
          </div>
          {codeExpiresAt ? (
            <>
              <p className="text-xs text-muted-foreground">
                Đã gửi mã tới {phone}, hiệu lực tới {formatDateTime(codeExpiresAt)}.
              </p>
              <div className="flex gap-2">
                <Input
                  inputMode="numeric"
                  autoComplete="one-time-code"
                  aria-label="Mã OTP"
                  placeholder="Mã OTP"
                  value={code}
                  onChange={(e) => setCode(e.target.value)}
                />
                <Button loading={link.isPending} disabled={!code.trim()} onClick={confirm}>
                  Xác nhận
                </Button>
              </div>
            </>
          ) : null}
          <Button variant="ghost" size="sm" onClick={() => setEditing(false)}>
            Hủy
          </Button>
        </div>
      )}
    </Section>
  );
}

// Thông tin xuất hóa đơn mặc định: dùng cho mọi đơn chưa khai riêng (khách hay mua cho công ty)
function InvoiceProfileSection() {
  const profile = useInvoiceProfile();
  const save = useSaveInvoiceProfile();
  // Bỏ mặc định → dựng lại form trống (lưu thì giữ form để còn thấy thông báo đã lưu)
  const [formKey, setFormKey] = useState(0);

  return (
    <Section title="Thông tin xuất hóa đơn mặc định">
      <p className="text-sm text-muted-foreground">
        Dùng cho mọi đơn chưa khai riêng. Không khai: hóa đơn cá nhân theo tên người nhận hàng.
      </p>
      {profile.isPending ? (
        <Skeleton className="h-40" />
      ) : (
        <InvoiceBuyerForm
          key={formKey}
          initial={profile.data}
          submitLabel="Lưu mặc định"
          onSubmit={(buyer) => save.mutateAsync(buyer)}
          extraActions={
            profile.data ? (
              <Button type="button" variant="ghost" loading={save.isPending} onClick={() => save.mutate(null, { onSuccess: () => setFormKey((k) => k + 1) })}>
                Bỏ mặc định
              </Button>
            ) : null
          }
        />
      )}
    </Section>
  );
}
