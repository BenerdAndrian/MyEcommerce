"use client";

import { ArrowLeft, Plus, Trash2 } from "lucide-react";
import Image from "next/image";
import Link from "next/link";
import { useRouter } from "next/navigation";
import { useState } from "react";
import { ConfirmButton } from "@/components/common/confirm-button";
import { PageHeader, StatusBadge } from "@/components/common/data-display";
import { DataTable, type Column } from "@/components/common/data-table";
import { Pagination } from "@/components/common/pagination";
import { Button } from "@/components/ui/button";
import { Card, CardContent, CardHeader, CardTitle } from "@/components/ui/card";
import { Alert, Badge, Skeleton } from "@/components/ui/feedback";
import { Input, Label, Select, Textarea } from "@/components/ui/input";
import { errorMessage } from "@/lib/api/errors";
import { formatDateTime } from "@/lib/format";
import { PROMOTION_STATE, promotionState, toLocalInput } from "./promotion-rules";
import {
  useAdminCampaign,
  useAdminCampaigns,
  useAdminPromotions,
  useCampaignMutations,
  type Campaign,
  type CampaignInput,
} from "./promotions-api";

// Chiến dịch = một đợt sale có tiêu đề, mô tả, ảnh banner và nhóm khuyến mãi (trang chủ / trang chiến dịch đọc ra).
export function CampaignList() {
  const [page, setPage] = useState(1);
  const list = useAdminCampaigns(page);
  const { toggle } = useCampaignMutations();
  const [creating, setCreating] = useState(false);

  const columns: Column<Campaign>[] = [
    {
      key: "title",
      header: "Chiến dịch",
      cell: (c) => (
        <div className="min-w-48">
          <Link href={`/admin/campaigns/${c.campaignId}`} className="font-medium hover:underline">
            {c.title}
          </Link>
          <p className="line-clamp-1 text-xs text-muted-foreground">{c.summaryContent}</p>
        </div>
      ),
    },
    {
      key: "time",
      header: "Thời gian",
      cell: (c) => (
        <span className="text-xs">
          {c.startedAt ? formatDateTime(c.startedAt) : "—"} → {c.endedAt ? formatDateTime(c.endedAt) : "—"}
        </span>
      ),
    },
    {
      key: "state",
      header: "Trạng thái",
      cell: (c) =>
        c.startedAt ? (
          <StatusBadge value={promotionState({ isActive: c.isActive, startedAt: c.startedAt, endedAt: c.endedAt })} map={PROMOTION_STATE} />
        ) : (
          <Badge>{c.isActive ? "Đang bật" : "Đã tắt"}</Badge>
        ),
    },
    {
      key: "actions",
      header: <span className="sr-only">Thao tác</span>,
      align: "right",
      cell: (c) => (
        <Button
          size="sm"
          variant="outline"
          loading={toggle.isPending && toggle.variables?.id === c.campaignId}
          onClick={() => toggle.mutate({ id: c.campaignId, active: !c.isActive })}
        >
          {c.isActive ? "Tắt" : "Bật"}
        </Button>
      ),
    },
  ];

  return (
    <div className="space-y-4">
      {creating ? (
        <CampaignForm onDone={() => setCreating(false)} />
      ) : (
        <Button onClick={() => setCreating(true)}>
          <Plus /> Thêm chiến dịch
        </Button>
      )}
      {list.isError ? <Alert tone="danger" title={errorMessage(list.error)} /> : null}
      {toggle.isError ? <Alert tone="danger" title={errorMessage(toggle.error)} /> : null}
      <DataTable columns={columns} rows={list.data?.items} rowKey={(c) => c.campaignId} isLoading={list.isPending} emptyTitle="Chưa có chiến dịch" />
      {list.data ? (
        <Pagination currentPage={list.data.currentPage} totalPages={list.data.totalPages} onPageChange={setPage} />
      ) : null}
    </div>
  );
}

function CampaignForm({ campaign, onDone }: { campaign?: Campaign; onDone: () => void }) {
  const router = useRouter();
  const { create, update } = useCampaignMutations();
  const [title, setTitle] = useState(campaign?.title ?? "");
  const [summary, setSummary] = useState(campaign?.summaryContent ?? "");
  const [description, setDescription] = useState(campaign?.description ?? "");
  const [start, setStart] = useState(toLocalInput(campaign?.startedAt));
  const [end, setEnd] = useState(toLocalInput(campaign?.endedAt));
  const [error, setError] = useState<string | null>(null);

  return (
    <form
      className="space-y-3 rounded-2xl border border-border bg-card p-4"
      onSubmit={async (e) => {
        e.preventDefault();
        if (!title.trim() || !summary.trim()) return setError("Nhập tiêu đề và nội dung tóm tắt.");
        if (start && end && new Date(end) <= new Date(start)) return setError("Thời gian kết thúc phải sau thời gian bắt đầu.");
        setError(null);
        const body: CampaignInput = {
          title: title.trim(),
          summaryContent: summary.trim(),
          description: description.trim() || null,
          startedAt: start ? new Date(start).toISOString() : null,
          endedAt: end ? new Date(end).toISOString() : null,
        };
        try {
          if (campaign) await update.mutateAsync({ id: campaign.campaignId, body });
          else {
            const created = await create.mutateAsync(body);
            router.push(`/admin/campaigns/${created.campaignId}`);
          }
          onDone();
        } catch (err) {
          setError(errorMessage(err));
        }
      }}
    >
      {error ? <Alert tone="danger" title={error} /> : null}
      <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
        <Labeled id="c-title" label="Tiêu đề">
          <Input id="c-title" maxLength={200} value={title} onChange={(e) => setTitle(e.target.value)} />
        </Labeled>
        <Labeled id="c-summary" label="Tóm tắt (hiện cho khách)">
          <Input id="c-summary" maxLength={500} value={summary} onChange={(e) => setSummary(e.target.value)} />
        </Labeled>
        <Labeled id="c-start" label="Bắt đầu">
          <Input id="c-start" type="datetime-local" value={start} onChange={(e) => setStart(e.target.value)} />
        </Labeled>
        <Labeled id="c-end" label="Kết thúc">
          <Input id="c-end" type="datetime-local" value={end} onChange={(e) => setEnd(e.target.value)} />
        </Labeled>
      </div>
      <Labeled id="c-desc" label="Mô tả chi tiết (không bắt buộc)">
        <Textarea id="c-desc" value={description} onChange={(e) => setDescription(e.target.value)} />
      </Labeled>
      <div className="flex gap-2">
        <Button type="submit" loading={create.isPending || update.isPending}>
          {campaign ? "Lưu" : "Tạo chiến dịch"}
        </Button>
        <Button type="button" variant="ghost" onClick={onDone}>
          Thôi
        </Button>
      </div>
    </form>
  );
}

export function CampaignDetailView({ id }: { id: number }) {
  const router = useRouter();
  const detail = useAdminCampaign(id);
  // Tìm theo mã / tên: danh sách chỉ trả 20 khuyến mãi mỗi trang, shop nhiều khuyến mãi vẫn gắn được
  const [promotionSearch, setPromotionSearch] = useState("");
  const promotions = useAdminPromotions({ search: promotionSearch.trim() || undefined, page: 1 });
  const { addPromotion, removePromotion, uploadImage, removeImage, remove } = useCampaignMutations();
  const [editing, setEditing] = useState(false);
  const [pick, setPick] = useState("");
  const [imageTitle, setImageTitle] = useState("");
  const [error, setError] = useState<string | null>(null);

  if (detail.isPending) return <Skeleton className="h-96" />;
  if (detail.isError) return <Alert tone="danger" title={errorMessage(detail.error)} />;
  const c = detail.data;
  const attached = new Set(c.promotions.map((p) => p.promotionId));
  const run = async (fn: () => Promise<unknown>) => {
    setError(null);
    try {
      await fn();
    } catch (e) {
      setError(errorMessage(e));
    }
  };

  return (
    <div className="space-y-6">
      <Button asChild variant="link" className="px-0">
        <Link href="/admin/campaigns">
          <ArrowLeft /> Chiến dịch
        </Link>
      </Button>
      <PageHeader title={c.title} description={c.summaryContent} actions={<Badge>{c.isActive ? "Đang bật" : "Đã tắt"}</Badge>} />
      {error ? <Alert tone="danger" title={error} /> : null}
      {editing ? (
        <CampaignForm campaign={c} onDone={() => setEditing(false)} />
      ) : (
        <div className="flex flex-wrap gap-2">
          <Button variant="outline" onClick={() => setEditing(true)}>
            Sửa thông tin
          </Button>
          <ConfirmButton
            size="md"
            confirmLabel="Xóa chiến dịch"
            onConfirm={() =>
              run(async () => {
                await remove.mutateAsync(id);
                router.replace("/admin/campaigns");
              })
            }
          >
            Xóa
          </ConfirmButton>
        </div>
      )}

      <Card>
        <CardHeader>
          <CardTitle>Khuyến mãi trong chiến dịch</CardTitle>
        </CardHeader>
        <CardContent className="space-y-3 text-sm">
          {c.promotions.length === 0 ? <p className="text-muted-foreground">Chưa gắn khuyến mãi nào.</p> : null}
          <ul className="space-y-2">
            {c.promotions.map((p) => (
              <li key={p.promotionId} className="flex flex-wrap items-center justify-between gap-2 rounded-xl border border-border p-3">
                <span>
                  <Link href={`/admin/promotions/${p.promotionId}`} className="font-medium hover:underline">
                    {p.promotionName}
                  </Link>{" "}
                  <span className="font-mono text-xs text-muted-foreground">{p.promotionCode}</span>
                </span>
                <span className="flex items-center gap-2">
                  <StatusBadge value={promotionState(p)} map={PROMOTION_STATE} />
                  <Button
                    variant="ghost"
                    size="icon"
                    aria-label={`Bỏ ${p.promotionName}`}
                    onClick={() => run(() => removePromotion.mutateAsync({ id, promotionId: p.promotionId }))}
                  >
                    <Trash2 />
                  </Button>
                </span>
              </li>
            ))}
          </ul>
          <div className="flex flex-wrap gap-2">
            <Input
              aria-label="Tìm khuyến mãi để gắn"
              placeholder="Tìm mã / tên khuyến mãi"
              className="w-56"
              value={promotionSearch}
              onChange={(e) => setPromotionSearch(e.target.value)}
            />
            <Select aria-label="Chọn khuyến mãi" className="min-w-64 flex-1" value={pick} onChange={(e) => setPick(e.target.value)}>
              <option value="">— Chọn khuyến mãi để gắn —</option>
              {(promotions.data?.items ?? [])
                .filter((p) => !attached.has(p.promotionId))
                .map((p) => (
                  <option key={p.promotionId} value={p.promotionId}>
                    {p.promotionName} ({p.promotionCode})
                  </option>
                ))}
            </Select>
            <Button
              disabled={!pick}
              loading={addPromotion.isPending}
              onClick={() =>
                run(async () => {
                  await addPromotion.mutateAsync({ id, promotionId: Number(pick) });
                  setPick("");
                })
              }
            >
              Gắn
            </Button>
          </div>
        </CardContent>
      </Card>

      <Card>
        <CardHeader>
          <CardTitle>Ảnh banner</CardTitle>
        </CardHeader>
        <CardContent className="space-y-3">
          <div className="grid grid-cols-1 gap-3 sm:grid-cols-2 lg:grid-cols-3">
            {c.images.map((img) => (
              <figure key={img.imageId} className="space-y-1">
                <div className="relative aspect-video overflow-hidden rounded-xl bg-muted">
                  <Image src={img.imageUrl} alt={img.title} fill sizes="320px" className="object-cover" />
                </div>
                <figcaption className="flex items-center justify-between gap-2 text-xs">
                  <span className="line-clamp-1">{img.title}</span>
                  <ConfirmButton confirmLabel="Xóa ảnh" onConfirm={() => run(() => removeImage.mutateAsync({ id, imageId: img.imageId }))}>
                    Xóa
                  </ConfirmButton>
                </figcaption>
              </figure>
            ))}
          </div>
          <div className="flex flex-wrap items-end gap-2">
            <Labeled id="img-title" label="Tiêu đề ảnh (không bắt buộc)">
              <Input id="img-title" maxLength={200} value={imageTitle} onChange={(e) => setImageTitle(e.target.value)} />
            </Labeled>
            <Labeled id="img-file" label="Tải ảnh lên">
              <Input
                id="img-file"
                type="file"
                accept="image/*"
                disabled={uploadImage.isPending}
                onChange={(e) => {
                  const file = e.target.files?.[0];
                  e.target.value = "";
                  if (file)
                    void run(async () => {
                      await uploadImage.mutateAsync({ id, file, title: imageTitle.trim() || null });
                      setImageTitle("");
                    });
                }}
              />
            </Labeled>
          </div>
        </CardContent>
      </Card>
    </div>
  );
}

function Labeled({ id, label, children }: { id: string; label: string; children: React.ReactNode }) {
  return (
    <div className="space-y-1.5">
      <Label htmlFor={id}>{label}</Label>
      {children}
    </div>
  );
}
