"use client";

import { ArrowLeft, Plus, Trash2 } from "lucide-react";
import Link from "next/link";
import { useRouter } from "next/navigation";
import { useState } from "react";
import { ConfirmButton } from "@/components/common/confirm-button";
import { PageHeader, StatusBadge } from "@/components/common/data-display";
import { Button } from "@/components/ui/button";
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card";
import { Alert, Skeleton } from "@/components/ui/feedback";
import { Input, Label, Select, Textarea } from "@/components/ui/input";
import { errorMessage } from "@/lib/api/errors";
import { PromotionCodes } from "./promotion-codes";
import {
  CHANNELS,
  emptyReward,
  fromPromotionDetail,
  GIFT_MODES,
  LIMITS,
  OPERATORS,
  PROMOTION_STATE,
  promotionState,
  RANK_RULE,
  REWARD_SCOPES,
  REWARD_TYPES,
  rewardNeeds,
  RULE_TYPES,
  TARGET_TYPES,
  toPromotionPayload,
  validatePromotionForm,
  type GiftModeValue,
  type PromotionFormValues,
  type RewardRow,
  type TargetKind,
} from "./promotion-rules";
import { useAdminPromotion, useAdminRanks, usePromotionMutations } from "./promotions-api";
import { ProductPicker, TargetPicker } from "./target-pickers";

const NEW_FORM: PromotionFormValues = {
  code: "",
  name: "",
  description: "",
  userApplied: false,
  isActive: true,
  priority: "1",
  stackable: false,
  channels: 3,
  usageLimit: "",
  logicalOperator: 0,
  startedAt: "",
  endedAt: "",
  noEnd: false,
  rules: [],
  rewards: [emptyReward()],
  targets: [],
};

// Trang tạo (id = null) / sửa khuyến mãi
export function PromotionEditorPage({ id }: { id: number | null }) {
  const detail = useAdminPromotion(id ?? 0, id !== null);
  if (id !== null && detail.isPending) return <Skeleton className="h-96" />;
  if (id !== null && detail.isError) return <Alert tone="danger" title={errorMessage(detail.error)} />;
  const initial = id !== null && detail.data ? fromPromotionDetail(detail.data) : NEW_FORM;
  return (
    <PromotionEditor
      key={id ?? "new"}
      id={id}
      initial={initial}
      state={detail.data ? promotionState(detail.data) : null}
      needsActiveCode={detail.data?.needsActiveCode ?? false}
    />
  );
}

function PromotionEditor({
  id,
  initial,
  state,
  needsActiveCode,
}: {
  id: number | null;
  needsActiveCode: boolean;
  initial: PromotionFormValues;
  state: ReturnType<typeof promotionState> | null;
}) {
  const router = useRouter();
  const { create, update, remove } = usePromotionMutations();
  const [form, setForm] = useState<PromotionFormValues>(initial);
  const [errors, setErrors] = useState<string[]>([]);
  const [saved, setSaved] = useState<string | null>(null);
  const ranks = useAdminRanks();
  const set = (patch: Partial<PromotionFormValues>) => setForm((f) => ({ ...f, ...patch }));
  const pending = create.isPending || update.isPending;

  const save = async () => {
    setSaved(null);
    const problems = validatePromotionForm(form);
    setErrors(problems);
    if (problems.length > 0) return;
    try {
      const body = toPromotionPayload(form);
      if (id === null) {
        const created = await create.mutateAsync(body);
        router.replace(`/admin/promotions/${created.promotionId}`);
      } else {
        await update.mutateAsync({ id, body });
        setSaved("Đã lưu khuyến mãi.");
      }
    } catch (error) {
      setErrors([errorMessage(error)]);
    }
  };

  return (
    <div className="space-y-6">
      <Button asChild variant="link" className="px-0">
        <Link href="/admin/promotions">
          <ArrowLeft /> Khuyến mãi
        </Link>
      </Button>
      <PageHeader
        title={id === null ? "Thêm khuyến mãi" : form.name || "Khuyến mãi"}
        description="Điều kiện (tất cả / một trong các điều kiện) → phần thưởng. Không chọn đối tượng = áp cho cả đơn."
        actions={state ? <StatusBadge value={state} map={PROMOTION_STATE} /> : null}
      />
      {errors.length > 0 ? (
        <Alert tone="danger" title="Chưa lưu được">
          <ul className="list-disc pl-4">
            {errors.map((e) => (
              <li key={e}>{e}</li>
            ))}
          </ul>
        </Alert>
      ) : null}
      {saved ? <Alert tone="success" title={saved} /> : null}

      <Card>
        <CardHeader>
          <CardTitle>Thông tin chung</CardTitle>
        </CardHeader>
        <CardContent className="grid gap-4 sm:grid-cols-2">
          <Field label="Mã khuyến mãi" id="p-code">
            <Input
              id="p-code"
              maxLength={LIMITS.code}
              value={form.code}
              onChange={(e) => set({ code: e.target.value })}
            />
          </Field>
          <Field label="Tên" id="p-name">
            <Input
              id="p-name"
              maxLength={LIMITS.name}
              value={form.name}
              onChange={(e) => set({ name: e.target.value })}
            />
          </Field>
          <Field label="Mô tả (không bắt buộc)" id="p-desc" wide>
            <Textarea
              id="p-desc"
              maxLength={LIMITS.description}
              value={form.description}
              onChange={(e) => set({ description: e.target.value })}
            />
          </Field>
          <Field label="Cách áp dụng" id="p-kind">
            <Select
              id="p-kind"
              value={String(form.userApplied)}
              onChange={(e) => set({ userApplied: e.target.value === "true" })}
            >
              <option value="false">Tự áp dụng khi đủ điều kiện</option>
              <option value="true">Khách nhập mã (voucher / coupon)</option>
            </Select>
          </Field>
          <Field label="Kênh bán" id="p-channel">
            <Select id="p-channel" value={form.channels} onChange={(e) => set({ channels: Number(e.target.value) })}>
              {CHANNELS.map((c) => (
                <option key={c.value} value={c.value}>
                  {c.label}
                </option>
              ))}
            </Select>
          </Field>
          <Field label="Bắt đầu" id="p-start">
            <Input
              id="p-start"
              type="datetime-local"
              value={form.startedAt}
              onChange={(e) => set({ startedAt: e.target.value })}
            />
          </Field>
          <Field label="Kết thúc" id="p-end">
            <Input
              id="p-end"
              type="datetime-local"
              disabled={form.noEnd}
              value={form.endedAt}
              onChange={(e) => set({ endedAt: e.target.value })}
            />
            <label className="mt-1 flex items-center gap-2 text-sm">
              <input type="checkbox" checked={form.noEnd} onChange={(e) => set({ noEnd: e.target.checked })} /> Không
              giới hạn thời gian
            </label>
          </Field>
          <Field label="Ưu tiên (số lớn áp trước)" id="p-priority">
            <Input
              id="p-priority"
              type="number"
              min={0}
              value={form.priority}
              onChange={(e) => set({ priority: e.target.value })}
            />
          </Field>
          <Field label="Giới hạn lượt dùng (trống = không giới hạn)" id="p-limit">
            <Input
              id="p-limit"
              type="number"
              min={1}
              value={form.usageLimit}
              onChange={(e) => set({ usageLimit: e.target.value })}
            />
          </Field>
          <div className="flex flex-wrap gap-6 text-sm sm:col-span-2">
            <label className="flex items-center gap-2">
              <input type="checkbox" checked={form.stackable} onChange={(e) => set({ stackable: e.target.checked })} />{" "}
              Cộng dồn với khuyến mãi khác
            </label>
            <label className="flex items-center gap-2">
              <input type="checkbox" checked={form.isActive} onChange={(e) => set({ isActive: e.target.checked })} />{" "}
              Đang bật
            </label>
          </div>
        </CardContent>
      </Card>

      <Card>
        <CardHeader>
          <CardTitle>Điều kiện</CardTitle>
          <CardDescription>Không có điều kiện = luôn đủ điều kiện trong thời gian chạy.</CardDescription>
        </CardHeader>
        <CardContent className="space-y-3">
          {form.rules.length > 1 ? (
            <Select
              aria-label="Kết hợp điều kiện"
              className="w-64"
              value={form.logicalOperator}
              onChange={(e) => set({ logicalOperator: Number(e.target.value) })}
            >
              <option value={0}>Thỏa tất cả điều kiện</option>
              <option value={1}>Thỏa một trong các điều kiện</option>
            </Select>
          ) : null}
          {form.rules.map((rule, i) => (
            <div key={i} className="flex flex-wrap items-center gap-2">
              <Select
                aria-label={`Loại điều kiện ${i + 1}`}
                className="w-64"
                value={rule.type}
                onChange={(e) =>
                  set({
                    rules: form.rules.map((r, j) => (j === i ? { ...r, type: Number(e.target.value), value: "" } : r)),
                  })
                }
              >
                {RULE_TYPES.map((t) => (
                  <option key={t.value} value={t.value}>
                    {t.label}
                  </option>
                ))}
              </Select>
              <Select
                aria-label={`Phép so sánh ${i + 1}`}
                className="w-20"
                value={rule.operator}
                onChange={(e) =>
                  set({ rules: form.rules.map((r, j) => (j === i ? { ...r, operator: Number(e.target.value) } : r)) })
                }
              >
                {OPERATORS.map((o) => (
                  <option key={o.value} value={o.value}>
                    {o.label}
                  </option>
                ))}
              </Select>
              {rule.type === RANK_RULE ? (
                <Select
                  aria-label={`Hạng ${i + 1}`}
                  className="w-48"
                  value={rule.value}
                  onChange={(e) =>
                    set({ rules: form.rules.map((r, j) => (j === i ? { ...r, value: e.target.value } : r)) })
                  }
                >
                  <option value="">— Chọn hạng —</option>
                  {(ranks.data ?? []).map((rank) => (
                    <option key={rank.rankId} value={rank.rankId}>
                      {rank.rankName} ({rank.requiredPoints} điểm)
                    </option>
                  ))}
                </Select>
              ) : (
                <Input
                  aria-label={`Giá trị ${i + 1}`}
                  className="w-40"
                  type="number"
                  min={0}
                  value={rule.value}
                  onChange={(e) =>
                    set({ rules: form.rules.map((r, j) => (j === i ? { ...r, value: e.target.value } : r)) })
                  }
                />
              )}
              <span className="text-sm text-muted-foreground">
                {RULE_TYPES.find((t) => t.value === rule.type)?.unit}
              </span>
              <Button
                type="button"
                variant="ghost"
                size="icon"
                aria-label={`Xóa điều kiện ${i + 1}`}
                onClick={() => set({ rules: form.rules.filter((_, j) => j !== i) })}
              >
                <Trash2 />
              </Button>
            </div>
          ))}
          <Button
            type="button"
            variant="outline"
            onClick={() => set({ rules: [...form.rules, { type: 0, operator: 1, value: "" }] })}
          >
            <Plus /> Thêm điều kiện
          </Button>
        </CardContent>
      </Card>

      <Card>
        <CardHeader>
          <CardTitle>Phần thưởng</CardTitle>
        </CardHeader>
        <CardContent className="space-y-4">
          {form.rewards.map((reward, i) => {
            const needs = rewardNeeds(reward.type);
            const patch = (p: Partial<typeof reward>) =>
              set({ rewards: form.rewards.map((r, j) => (j === i ? { ...r, ...p } : r)) });
            return (
              <div key={i} className="space-y-2 rounded-xl border border-border p-3">
                <div className="flex flex-wrap items-center gap-2">
                  <Select
                    aria-label={`Loại thưởng ${i + 1}`}
                    className="w-56"
                    value={reward.type}
                    onChange={(e) => patch({ type: Number(e.target.value) })}
                  >
                    {REWARD_TYPES.map((t) => (
                      <option key={t.value} value={t.value}>
                        {t.label}
                      </option>
                    ))}
                  </Select>
                  {needs === "amount" || needs === "percent" ? (
                    <>
                      <Input
                        aria-label={needs === "percent" ? `Phần trăm ${i + 1}` : `Số tiền ${i + 1}`}
                        className="w-36"
                        type="number"
                        min={0}
                        max={needs === "percent" ? 100 : undefined}
                        placeholder={needs === "percent" ? "%" : "₫"}
                        value={reward.value}
                        onChange={(e) => patch({ value: e.target.value })}
                      />
                      <Select
                        aria-label={`Phạm vi thưởng ${i + 1}`}
                        className="w-48"
                        value={reward.scope}
                        onChange={(e) => patch({ scope: Number(e.target.value) })}
                      >
                        {REWARD_SCOPES.map((s) => (
                          <option key={s.value} value={s.value}>
                            {s.label}
                          </option>
                        ))}
                      </Select>
                    </>
                  ) : null}
                  {needs === "percent" ? (
                    <Input
                      aria-label={`Giảm tối đa ${i + 1}`}
                      className="w-44"
                      type="number"
                      min={0}
                      placeholder="Giảm tối đa (₫)"
                      value={reward.maxDiscount}
                      onChange={(e) => patch({ maxDiscount: e.target.value })}
                    />
                  ) : null}
                  {form.rewards.length > 1 ? (
                    <Button
                      type="button"
                      variant="ghost"
                      size="icon"
                      aria-label={`Xóa thưởng ${i + 1}`}
                      onClick={() => set({ rewards: form.rewards.filter((_, j) => j !== i) })}
                    >
                      <Trash2 />
                    </Button>
                  ) : null}
                </div>
                {needs === "gift" ? <GiftRewardFields index={i} reward={reward} patch={patch} /> : null}
              </div>
            );
          })}
          <Button type="button" variant="outline" onClick={() => set({ rewards: [...form.rewards, emptyReward()] })}>
            <Plus /> Thêm phần thưởng
          </Button>
        </CardContent>
      </Card>

      <TargetsCard form={form} set={set} />

      <div className="flex flex-wrap gap-2">
        <Button onClick={save} loading={pending}>
          {id === null ? "Tạo khuyến mãi" : "Lưu thay đổi"}
        </Button>
        {id !== null ? (
          <ConfirmButton
            size="md"
            confirmLabel="Xóa khuyến mãi"
            loading={remove.isPending}
            onConfirm={async () => {
              try {
                await remove.mutateAsync(id);
                router.replace("/admin/promotions");
              } catch (error) {
                setErrors([errorMessage(error)]);
              }
            }}
          >
            Xóa
          </ConfirmButton>
        ) : null}
      </div>

      {needsActiveCode ? (
        <Alert tone="warning" title="Khuyến mãi này cần mã nhưng chưa có voucher / coupon nào dùng được">
          Khách chưa hưởng được khuyến mãi. Tạo voucher (cấp cho khách hoặc cho khách tự lấy) hoặc coupon bên dưới.
        </Alert>
      ) : null}
      {id !== null && initial.userApplied ? (
        <PromotionCodes promotionId={id} promotionEnd={initial.noEnd ? null : initial.endedAt} />
      ) : null}
    </div>
  );
}

function TargetsCard({ form, set }: { form: PromotionFormValues; set: (patch: Partial<PromotionFormValues>) => void }) {
  const [kind, setKind] = useState<TargetKind>("category");
  return (
    <Card>
      <CardHeader>
        <CardTitle>Áp dụng cho</CardTitle>
        <CardDescription>Bỏ trống = giảm trên cả đơn. Có đối tượng = chỉ các sản phẩm khớp.</CardDescription>
      </CardHeader>
      <CardContent className="space-y-3">
        {form.targets.length > 0 ? (
          <ul className="flex flex-wrap gap-2">
            {form.targets.map((t, i) => (
              <li
                key={`${t.kind}-${t.id}-${i}`}
                className="flex items-center gap-1 rounded-full bg-muted px-3 py-1 text-sm"
              >
                {TARGET_TYPES.find((x) => x.value === t.kind)?.label}: {t.label}
                <button
                  type="button"
                  aria-label={`Bỏ ${t.label}`}
                  className="ml-1 text-muted-foreground hover:text-foreground"
                  onClick={() => set({ targets: form.targets.filter((_, j) => j !== i) })}
                >
                  ×
                </button>
              </li>
            ))}
          </ul>
        ) : (
          <p className="text-sm text-muted-foreground">Đang áp cho cả đơn.</p>
        )}
        <div className="flex flex-wrap items-start gap-2">
          <Select
            aria-label="Loại đối tượng"
            className="w-56"
            value={kind}
            onChange={(e) => setKind(e.target.value as TargetKind)}
          >
            {TARGET_TYPES.map((t) => (
              <option key={t.value} value={t.value}>
                {t.label}
              </option>
            ))}
          </Select>
          <div className="min-w-64 flex-1">
            <TargetPicker
              key={kind}
              kind={kind}
              onPick={(picked) => {
                if (form.targets.some((t) => t.kind === kind && t.id === picked.id)) return;
                set({
                  targets: [...form.targets, { kind, id: picked.id, productId: picked.productId, label: picked.label }],
                });
              }}
            />
          </div>
        </div>
      </CardContent>
    </Card>
  );
}

// Quà tặng: kiểu quà (phiên bản cố định / sản phẩm, phiên bản nào cũng được / cùng phiên bản khách mua), số lượng, lặp theo bội số
function GiftRewardFields({
  index,
  reward,
  patch,
}: {
  index: number;
  reward: RewardRow;
  patch: (p: Partial<RewardRow>) => void;
}) {
  const mode = GIFT_MODES.find((item) => item.value === reward.giftMode) ?? GIFT_MODES[0];
  const chosen =
    reward.giftMode === 0 ? reward.variantId !== null : reward.giftMode === 1 ? reward.productId !== null : true;
  return (
    <div className="space-y-3 rounded-xl bg-muted/50 p-3">
      <div className="space-y-1.5">
        <Label htmlFor={`gift-mode-${index}`}>Quà là</Label>
        <Select
          id={`gift-mode-${index}`}
          value={reward.giftMode}
          onChange={(e) =>
            patch({
              giftMode: Number(e.target.value) as GiftModeValue,
              productId: null,
              variantId: null,
              giftLabel: "",
            })
          }
        >
          {GIFT_MODES.map((item) => (
            <option key={item.value} value={item.value}>
              {item.label}
            </option>
          ))}
        </Select>
        <p className="text-xs text-muted-foreground">{mode.hint}</p>
      </div>
      {reward.giftMode !== 2 ? (
        chosen ? (
          <p className="text-sm">
            Quà: <span className="font-medium">{reward.giftLabel || `#${reward.variantId ?? reward.productId}`}</span>{" "}
            <Button
              type="button"
              variant="link"
              size="sm"
              onClick={() => patch({ variantId: null, productId: null, giftLabel: "" })}
            >
              Đổi quà
            </Button>
          </p>
        ) : (
          <ProductPicker
            withVariant={reward.giftMode === 0}
            onPick={(p) =>
              reward.giftMode === 0
                ? patch({ variantId: p.id, productId: p.productId, giftLabel: p.label })
                : patch({ productId: p.id, variantId: null, giftLabel: p.label })
            }
          />
        )
      ) : null}
      <div className="flex flex-wrap items-center gap-4">
        <div className="flex items-center gap-2">
          <Label htmlFor={`gift-qty-${index}`}>Số lượng quà</Label>
          <Input
            id={`gift-qty-${index}`}
            aria-label={`Số lượng quà ${index + 1}`}
            className="w-24"
            type="number"
            min={1}
            value={reward.quantity}
            onChange={(e) => patch({ quantity: e.target.value })}
          />
        </div>
        <label className="flex items-center gap-2 text-sm">
          <input type="checkbox" checked={reward.repeat} onChange={(e) => patch({ repeat: e.target.checked })} />
          Lặp theo bội số điều kiện (mua 5 tặng 1 → mua 10 tặng 2)
        </label>
      </div>
    </div>
  );
}

function Field({
  label,
  id,
  wide,
  children,
}: {
  label: string;
  id: string;
  wide?: boolean;
  children: React.ReactNode;
}) {
  return (
    <div className={wide ? "space-y-1.5 sm:col-span-2" : "space-y-1.5"}>
      <Label htmlFor={id}>{label}</Label>
      {children}
    </div>
  );
}
