"use client";

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { api, complete, type Schemas } from "@/lib/api/client";
import { toApiError } from "@/lib/api/errors";
import type { IssuerDocument, IssuerFields, IssuerProfile, IssuerRevision } from "./issuer-rules";

// Hồ sơ người bán: đọc, khai (Admin), duyệt / từ chối bản sửa (Kế toán), lịch sử bản sửa, chứng từ (tải lên / link tải / gỡ).
const KEY = ["invoice-issuers"] as const;

export function useIssuerProfiles() {
  return useQuery({
    queryKey: KEY,
    queryFn: async () => complete((await api.GET("/api/admin/invoice-issuers")).data!) satisfies IssuerProfile[],
  });
}

export function useIssuerRevisions(profileId: number | undefined) {
  return useQuery({
    queryKey: [...KEY, "revisions", profileId],
    enabled: profileId !== undefined,
    queryFn: async () =>
      complete(
        (
          await api.GET("/api/admin/invoice-issuers/{profileId}/revisions", {
            params: { path: { profileId: profileId! } },
          })
        ).data!,
      ) satisfies IssuerRevision[],
  });
}

export function useIssuerDocuments(profileId: number | undefined) {
  return useQuery({
    queryKey: [...KEY, "documents", profileId],
    enabled: profileId !== undefined,
    queryFn: async () =>
      (
        await api.GET("/api/admin/invoice-issuers/{profileId}/documents", {
          params: { path: { profileId: profileId! } },
        })
      ).data! satisfies IssuerDocument[],
  });
}

export type IssuerAction =
  | { kind: "save"; fields: IssuerFields }
  | { kind: "approve"; profileId: number; note?: string }
  | { kind: "reject"; profileId: number; note: string }
  | { kind: "upload"; profileId: number; file: File; documentKind: number; note?: string }
  | { kind: "removeDocument"; documentId: number };

export function useIssuerAction() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (action: IssuerAction) => {
      switch (action.kind) {
        case "save":
          return void (await api.PUT("/api/admin/invoice-issuers/default", {
            body: action.fields as unknown as Schemas["InvoiceIssuerProfileUpsertDto"],
          }));
        case "approve":
          return void (await api.POST("/api/admin/invoice-issuers/{profileId}/approve", {
            params: { path: { profileId: action.profileId } },
            body: { note: action.note?.trim() || undefined },
          }));
        case "reject":
          return void (await api.POST("/api/admin/invoice-issuers/{profileId}/reject-revision", {
            params: { path: { profileId: action.profileId } },
            body: { note: action.note.trim() },
          }));
        case "upload": {
          // multipart: gọi thẳng qua BFF (openapi-fetch không dựng form file)
          const form = new FormData();
          form.append("File", action.file);
          form.append("Kind", String(action.documentKind));
          if (action.note?.trim()) form.append("Note", action.note.trim());
          const response = await fetch(`/bff/api/admin/invoice-issuers/${action.profileId}/documents`, {
            method: "POST",
            body: form,
          });
          if (!response.ok) throw toApiError(response.status, await response.json().catch(() => null));
          return;
        }
        case "removeDocument":
          return void (await api.DELETE("/api/admin/invoice-issuer-documents/{documentId}", {
            params: { path: { documentId: action.documentId } },
          }));
      }
    },
    onSettled: () => queryClient.invalidateQueries({ queryKey: KEY }),
  });
}

// Chứng từ là file riêng tư: xin link tải ký hạn ngắn khi bấm mở
export async function issuerDocumentUrl(documentId: number): Promise<string> {
  const data = (
    await api.GET("/api/admin/invoice-issuer-documents/{documentId}/download-link", {
      params: { path: { documentId } },
    })
  ).data! satisfies { url: string };
  return data.url;
}
