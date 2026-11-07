"use client";

import { FileUp, Trash2 } from "lucide-react";
import { useState } from "react";
import { ConfirmButton } from "@/components/common/confirm-button";
import { Button } from "@/components/ui/button";
import { Alert, Badge, Skeleton } from "@/components/ui/feedback";
import { Input, Select, Textarea } from "@/components/ui/input";
import { useSession } from "@/features/auth/session-context";
import { errorMessage } from "@/lib/api/errors";
import { hasRole } from "@/lib/auth/roles";
import { formatDateTime, formatUserName } from "@/lib/format";
import {
  issuerDocumentUrl,
  useIssuerAction,
  useIssuerDocuments,
  useIssuerProfiles,
  useIssuerRevisions,
} from "./issuer-api";
import {
  DOCUMENT_KIND,
  EMPTY_ISSUER,
  ENTITY_TYPE,
  FIELD_LABELS,
  INVOICE_KIND,
  ISSUE_TIMING,
  REVISION_STATUS,
  TAX_METHOD,
  approvalBlocker,
  changedFields,
  formatField,
  issuerState,
  toUpsertBody,
  type IssuerFields,
  type IssuerProfile,
} from "./issuer-rules";

const STATE_BADGE = {
  missing: { label: "Chưa khai", tone: "warning" },
  draft: { label: "Chờ kế toán duyệt", tone: "warning" },
  approved: { label: "Đã duyệt", tone: "success" },
  revisionPending: { label: "Đã duyệt · có bản sửa chờ duyệt", tone: "info" },
} as const;

// Hồ sơ người bán mặc định của shop (dùng cho đơn online): khai thông tin in trên hóa đơn + diện pháp lý,
// kế toán duyệt (khác người khai, cần thông báo 01/TB-ĐKĐT). Hồ sơ cửa hàng (POS, module tùy chọn) chỉ hiện để tham khảo.
export function IssuerProfileScreen() {
  const { user } = useSession();
  const profiles = useIssuerProfiles();
  if (profiles.isPending) return <Skeleton className="h-96" />;
  if (profiles.isError) return <Alert tone="danger" title={errorMessage(profiles.error)} />;
  const profile = profiles.data.find((p) => p.storeId === null);
  const stores = profiles.data.filter((p) => p.storeId !== null);
  const me = {
    id: user?.id ?? 0,
    isAdmin: user ? hasRole(user.roles, "Admin") : false,
    isAccountant: user ? hasRole(user.roles, "Accountant") : false,
  };
  const state = issuerState(profile);

  return (
    <div className="space-y-6">
      <div className="flex flex-wrap items-center gap-3">
        <Badge tone={STATE_BADGE[state].tone}>{STATE_BADGE[state].label}</Badge>
        {profile?.regimeConfirmedAt ? (
          <span className="text-sm text-muted-foreground">
            Duyệt lúc {formatDateTime(profile.regimeConfirmedAt)} bởi{" "}
            {formatUserName(profile.regimeConfirmedByUserName, profile.regimeConfirmedByUserId)}
          </span>
        ) : null}
      </div>

      {profile && profile.problems.length > 0 ? (
        <Alert tone="danger" title="Hồ sơ còn lỗi (chưa phát hành được qua nhà cung cấp thật)">
          <ul className="list-disc pl-4">
            {profile.problems.map((p) => (
              <li key={p}>{p}</li>
            ))}
          </ul>
        </Alert>
      ) : null}
      {profile?.regimeBasis ? (
        <Alert title={`Theo diện: ${profile.regimeBasis}`}>
          {profile.requiredKind !== null ? `Bắt buộc: ${INVOICE_KIND[profile.requiredKind]}. ` : ""}
          Cách lập được phép: {profile.allowedTimings.map((t) => ISSUE_TIMING[t]).join(", ") || "—"}. Bảng luật{" "}
          {profile.regimeRuleVersion}.
        </Alert>
      ) : null}

      {profile ? <ApprovalPanel profile={profile} me={me} /> : null}

      {me.isAdmin ? (
        <IssuerForm key={JSON.stringify(profile ?? null)} profile={profile} />
      ) : (
        <p className="text-sm text-muted-foreground">Chỉ quản trị viên khai / sửa hồ sơ; kế toán xem và duyệt.</p>
      )}

      {profile ? <DocumentsSection profile={profile} /> : null}
      {profile ? <RevisionHistory profileId={profile.profileId} /> : null}

      {stores.length > 0 ? (
        <section className="space-y-2 rounded-2xl border border-border bg-card p-5 text-sm">
          <h3 className="font-semibold">Hồ sơ riêng của cửa hàng (bán tại quầy)</h3>
          <ul className="divide-y divide-border">
            {stores.map((s) => (
              <li key={s.profileId} className="flex flex-wrap justify-between gap-2 py-2">
                <span>
                  Cửa hàng #{s.storeId} · {s.series ?? "ký hiệu theo hồ sơ mặc định"}
                </span>
                <Badge tone={STATE_BADGE[issuerState(s)].tone}>{STATE_BADGE[issuerState(s)].label}</Badge>
              </li>
            ))}
          </ul>
        </section>
      ) : null}
    </div>
  );
}

function ApprovalPanel({ profile, me }: { profile: IssuerProfile; me: { id: number; isAccountant: boolean } }) {
  const action = useIssuerAction();
  const [note, setNote] = useState("");
  const state = issuerState(profile);
  if (state === "approved") return null;
  const blocker = approvalBlocker(profile, me);
  const revision = profile.pendingRevision;
  const changes = revision ? changedFields(profile, revision.proposed) : [];

  return (
    <section className="space-y-3 rounded-2xl border border-info/30 bg-card p-5 text-sm">
      <h3 className="text-lg font-semibold">{revision ? "Bản sửa chờ duyệt" : "Duyệt hồ sơ"}</h3>
      {revision ? (
        <>
          <p className="text-muted-foreground">
            Đề xuất bởi {formatUserName(revision.proposedByUserName, revision.proposedByUserId)} lúc{" "}
            {formatDateTime(revision.proposedAt)}. Hóa đơn vẫn lập theo hồ sơ đang dùng tới khi bản sửa được duyệt.
          </p>
          <table className="w-full">
            <thead className="text-left text-xs text-muted-foreground">
              <tr>
                <th className="py-1 font-medium">Thông tin</th>
                <th className="py-1 font-medium">Đang dùng</th>
                <th className="py-1 font-medium">Đề xuất</th>
              </tr>
            </thead>
            <tbody className="divide-y divide-border">
              {changes.map((key) => (
                <tr key={key}>
                  <td className="py-1.5 pr-3">{FIELD_LABELS[key]}</td>
                  <td className="py-1.5 pr-3 text-muted-foreground">{formatField(key, profile[key])}</td>
                  <td className="py-1.5 font-medium">{formatField(key, revision.proposed[key])}</td>
                </tr>
              ))}
            </tbody>
          </table>
          {revision.problems.length > 0 ? (
            <Alert tone="danger" title="Bản sửa còn lỗi">
              <ul className="list-disc pl-4">
                {revision.problems.map((p) => (
                  <li key={p}>{p}</li>
                ))}
              </ul>
            </Alert>
          ) : null}
        </>
      ) : (
        <p className="text-muted-foreground">
          Khai bởi {formatUserName(profile.updatedByUserName, profile.updatedByUserId)}. Kế toán kiểm thông tin với
          thông báo chấp nhận của cơ quan thuế rồi duyệt.
        </p>
      )}
      {blocker ? (
        <p className="text-warning">{blocker}</p>
      ) : (
        <div className="space-y-2">
          <Textarea
            aria-label="Ghi chú duyệt"
            placeholder="Ghi chú (bắt buộc khi từ chối bản sửa)"
            maxLength={500}
            value={note}
            onChange={(e) => setNote(e.target.value)}
          />
          <div className="flex flex-wrap gap-2">
            <ConfirmButton
              loading={action.isPending}
              confirmLabel="Xác nhận duyệt"
              onConfirm={() => action.mutate({ kind: "approve", profileId: profile.profileId, note })}
            >
              Duyệt
            </ConfirmButton>
            {revision ? (
              <ConfirmButton
                loading={action.isPending}
                disabled={!note.trim()}
                confirmLabel="Xác nhận từ chối"
                onConfirm={() => action.mutate({ kind: "reject", profileId: profile.profileId, note })}
              >
                Từ chối bản sửa
              </ConfirmButton>
            ) : null}
          </div>
        </div>
      )}
      {action.isError ? <Alert tone="danger" title={errorMessage(action.error)} /> : null}
    </section>
  );
}

function IssuerForm({ profile }: { profile: IssuerProfile | undefined }) {
  const action = useIssuerAction();
  const source: IssuerFields = profile?.pendingRevision?.proposed ?? profile ?? EMPTY_ISSUER;
  const [fields, setFields] = useState<IssuerFields>({
    ...EMPTY_ISSUER,
    ...Object.fromEntries(
      Object.keys(EMPTY_ISSUER).map((k) => [
        k,
        source[k as keyof IssuerFields] ?? EMPTY_ISSUER[k as keyof IssuerFields],
      ]),
    ),
  } as IssuerFields);
  const approved = Boolean(profile?.regimeConfirmedAt);
  const set = <K extends keyof IssuerFields>(key: K, value: IssuerFields[K]) =>
    setFields((f) => ({ ...f, [key]: value }));
  const text = (
    key: "sellerName" | "sellerTaxCode" | "sellerAddress" | "providerCode" | "templateCode" | "series",
    max: number,
    hint?: string,
  ) => (
    <label className="space-y-1">
      <span className="block font-medium">{FIELD_LABELS[key]}</span>
      <Input maxLength={max} value={fields[key] ?? ""} onChange={(e) => set(key, e.target.value)} />
      {hint ? <span className="block text-xs text-muted-foreground">{hint}</span> : null}
    </label>
  );
  const select = (key: "kind" | "timing" | "entityType" | "taxMethod", options: Record<number, string>) => (
    <label className="space-y-1">
      <span className="block font-medium">{FIELD_LABELS[key]}</span>
      <Select value={fields[key]} onChange={(e) => set(key, Number(e.target.value))}>
        {Object.entries(options).map(([value, label]) => (
          <option key={value} value={value}>
            {label}
          </option>
        ))}
      </Select>
    </label>
  );

  return (
    <form
      className="space-y-4 rounded-2xl border border-border bg-card p-5 text-sm"
      onSubmit={(e) => {
        e.preventDefault();
        action.mutate({ kind: "save", fields: toUpsertBody(fields) });
      }}
    >
      <div className="space-y-1">
        <h3 className="text-lg font-semibold">Thông tin người bán</h3>
        <p className="text-muted-foreground">
          {approved
            ? "Hồ sơ đã duyệt bị khóa: lưu sẽ tạo bản sửa chờ kế toán duyệt (bản chờ cũ, nếu có, bị thay)."
            : "Lưu xong, kế toán (người khác bạn) kiểm và duyệt."}
        </p>
      </div>
      <div className="grid gap-3 sm:grid-cols-2">
        {text("sellerName", 200)}
        {text("sellerTaxCode", 20, "10 số (doanh nghiệp) hoặc 10-3 (chi nhánh)")}
        <div className="sm:col-span-2">{text("sellerAddress", 500)}</div>
        {text("providerCode", 30, "Mã nhà cung cấp đã tích hợp; bỏ trống = theo cấu hình hệ thống")}
        {text("templateCode", 20, "Theo thông báo đăng ký, vd. 1")}
        {text("series", 20, "Vd. C26TAA: C/K + 2 số năm + loại + 2 chữ")}
        {select("kind", INVOICE_KIND)}
        {select("timing", ISSUE_TIMING)}
        {select("entityType", ENTITY_TYPE)}
        {select("taxMethod", TAX_METHOD)}
      </div>
      <div className="flex flex-wrap gap-6">
        <label className="flex items-center gap-2">
          <input
            type="checkbox"
            className="size-4 accent-[var(--ink)]"
            checked={fields.sellsDirectlyToConsumers}
            onChange={(e) => set("sellsDirectlyToConsumers", e.target.checked)}
          />
          {FIELD_LABELS.sellsDirectlyToConsumers}
        </label>
        <label className="flex items-center gap-2">
          <input
            type="checkbox"
            className="size-4 accent-[var(--ink)]"
            checked={fields.annualRevenueAtLeastOneBillion}
            onChange={(e) => set("annualRevenueAtLeastOneBillion", e.target.checked)}
          />
          {FIELD_LABELS.annualRevenueAtLeastOneBillion} (hộ kinh doanh)
        </label>
      </div>
      {action.isError && action.variables?.kind === "save" ? (
        <Alert tone="danger" title={errorMessage(action.error)} />
      ) : null}
      {action.isSuccess && action.variables?.kind === "save" ? (
        <Alert tone="success" title={approved ? "Đã gửi bản sửa chờ duyệt." : "Đã lưu hồ sơ."} />
      ) : null}
      <Button type="submit" loading={action.isPending && action.variables?.kind === "save"}>
        {approved ? "Gửi bản sửa chờ duyệt" : "Lưu hồ sơ"}
      </Button>
    </form>
  );
}

function DocumentsSection({ profile }: { profile: IssuerProfile }) {
  const documents = useIssuerDocuments(profile.profileId);
  const action = useIssuerAction();
  const [file, setFile] = useState<File | null>(null);
  const [kind, setKind] = useState(0);
  const [note, setNote] = useState("");
  const [linkError, setLinkError] = useState<string | null>(null);
  const locked = Boolean(profile.regimeConfirmedAt);

  return (
    <section className="space-y-3 rounded-2xl border border-border bg-card p-5 text-sm">
      <h3 className="text-lg font-semibold">Chứng từ</h3>
      <p className="text-muted-foreground">
        Thông báo chấp nhận 01/TB-ĐKĐT là bắt buộc để duyệt. File lưu riêng tư (PDF / ảnh, tối đa 10 MB), mở bằng link
        có hạn.
        {locked ? " Hồ sơ đã duyệt: chứng từ là bằng chứng của lần duyệt, không gỡ được." : ""}
      </p>
      {documents.isPending ? <Skeleton className="h-12" /> : null}
      <ul className="divide-y divide-border">
        {documents.data?.map((doc) => (
          <li key={doc.documentId} className="flex flex-wrap items-center gap-3 py-2">
            <span className="min-w-0 flex-1">
              <button
                type="button"
                className="font-medium underline-offset-4 hover:underline disabled:no-underline"
                disabled={doc.removedAt !== null}
                onClick={async () => {
                  setLinkError(null);
                  try {
                    window.open(await issuerDocumentUrl(doc.documentId), "_blank", "noopener");
                  } catch (e) {
                    setLinkError(errorMessage(e));
                  }
                }}
              >
                {doc.fileName}
              </button>
              <span className="block text-xs text-muted-foreground">
                {DOCUMENT_KIND[doc.kind]} ·{" "}
                {(doc.sizeBytes / 1024).toLocaleString("vi-VN", { maximumFractionDigits: 0 })} KB ·{" "}
                {formatDateTime(doc.uploadedAt)}
                {doc.note ? ` · ${doc.note}` : ""}
              </span>
            </span>
            {doc.removedAt ? (
              <Badge>Đã gỡ</Badge>
            ) : !locked ? (
              <ConfirmButton
                loading={action.isPending && action.variables?.kind === "removeDocument"}
                confirmLabel="Xác nhận gỡ"
                onConfirm={() => action.mutate({ kind: "removeDocument", documentId: doc.documentId })}
              >
                <Trash2 /> Gỡ
              </ConfirmButton>
            ) : null}
          </li>
        ))}
      </ul>
      {documents.data?.length === 0 ? <p className="text-muted-foreground">Chưa có chứng từ.</p> : null}
      {linkError ? <p className="text-xs text-danger">{linkError}</p> : null}
      <form
        className="flex flex-wrap items-end gap-2"
        onSubmit={async (e) => {
          e.preventDefault();
          if (!file) return;
          try {
            await action.mutateAsync({ kind: "upload", profileId: profile.profileId, file, documentKind: kind, note });
            setFile(null);
            setNote("");
            (e.target as HTMLFormElement).reset();
          } catch {
            // lỗi hiện bên dưới
          }
        }}
      >
        <Select
          aria-label="Loại chứng từ"
          className="w-auto"
          value={kind}
          onChange={(e) => setKind(Number(e.target.value))}
        >
          {Object.entries(DOCUMENT_KIND).map(([value, label]) => (
            <option key={value} value={value}>
              {label}
            </option>
          ))}
        </Select>
        <Input
          type="file"
          aria-label="Chọn file chứng từ"
          accept="application/pdf,image/png,image/jpeg"
          className="w-64"
          onChange={(e) => setFile(e.target.files?.[0] ?? null)}
        />
        <Input
          aria-label="Ghi chú chứng từ"
          placeholder="Ghi chú"
          maxLength={500}
          className="w-48"
          value={note}
          onChange={(e) => setNote(e.target.value)}
        />
        <Button
          type="submit"
          variant="outline"
          disabled={!file}
          loading={action.isPending && action.variables?.kind === "upload"}
        >
          <FileUp /> Tải lên
        </Button>
      </form>
      {action.isError && (action.variables?.kind === "upload" || action.variables?.kind === "removeDocument") ? (
        <Alert tone="danger" title={errorMessage(action.error)} />
      ) : null}
    </section>
  );
}

function RevisionHistory({ profileId }: { profileId: number }) {
  const revisions = useIssuerRevisions(profileId);
  if (!revisions.data || revisions.data.length === 0) return null;
  return (
    <section className="space-y-2 rounded-2xl border border-border bg-card p-5 text-sm">
      <h3 className="font-semibold">Lịch sử bản sửa</h3>
      <ol className="space-y-1 border-l border-border pl-3">
        {revisions.data.map((r) => (
          <li key={r.revisionId}>
            <span className="font-medium">{REVISION_STATUS[r.status] ?? r.status}</span> · đề xuất bởi{" "}
            {formatUserName(r.proposedByUserName, r.proposedByUserId)} lúc {formatDateTime(r.proposedAt)}
            {r.decidedAt
              ? ` · quyết định bởi ${formatUserName(r.decidedByUserName, r.decidedByUserId)} lúc ${formatDateTime(r.decidedAt)}`
              : ""}
            {r.decisionNote ? <span className="block text-muted-foreground">{r.decisionNote}</span> : null}
          </li>
        ))}
      </ol>
    </section>
  );
}
