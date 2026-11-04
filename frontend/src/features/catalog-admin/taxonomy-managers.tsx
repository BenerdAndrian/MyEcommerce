"use client";

import { Search } from "lucide-react";
import Link from "next/link";
import { useState } from "react";
import { Pagination } from "@/components/common/pagination";
import { Button } from "@/components/ui/button";
import { Badge } from "@/components/ui/feedback";
import { Input } from "@/components/ui/input";
import { formatNumber } from "@/lib/format";
import { EntityManager, type FieldSpec } from "./entity-manager";
import {
  useAdminBrands,
  useAdminCategories,
  useAdminTags,
  useBrandMutations,
  useCategoryMutations,
  useTagMutations,
  type AdminBrand,
  type AdminCategory,
  type AdminTag,
} from "./taxonomy-api";

// Giới hạn độ dài lấy đúng theo DTO / validator backend của từng loại
const CATEGORY_FIELDS: FieldSpec[] = [
  { name: "categoryName", label: "Tên danh mục", max: 100, required: true },
  { name: "categoryDescription", label: "Mô tả", max: 500, multiline: true },
];

const BRAND_FIELDS: FieldSpec[] = [
  { name: "name", label: "Tên thương hiệu", max: 100, required: true },
  { name: "description", label: "Mô tả", max: 500, multiline: true },
  { name: "logoUrl", label: "Đường dẫn logo", max: 500, hint: "Link ảnh logo (https://…)" },
  { name: "websiteUrl", label: "Website", max: 500 },
];

// Tag: cột DB không giới hạn độ dài và backend chưa có validator → giới hạn ở đây chỉ là mức hợp lý cho giao diện
const TAG_FIELDS: FieldSpec[] = [
  { name: "title", label: "Tên hiển thị", max: 100 },
  { name: "tagCode", label: "Mã tag", max: 50, required: true, hint: "Mã ngắn, không trùng (vd. NEW, SALE)" },
  { name: "slug", label: "Slug", max: 100, required: true, slugFrom: "title", hint: "Dùng trên đường dẫn; tự gợi ý từ tên" },
  { name: "description", label: "Mô tả", max: 500, required: true, multiline: true },
];

export function CategoryManager() {
  const categories = useAdminCategories();
  const { save, remove } = useCategoryMutations();

  return (
    <EntityManager<AdminCategory>
      noun="danh mục"
      rows={categories.data}
      isLoading={categories.isPending}
      error={categories.error}
      rowKey={(row) => row.categoryID}
      fields={CATEGORY_FIELDS}
      columns={[
        { key: "name", header: "Tên", cell: (row) => <span className="font-medium">{row.categoryName}</span> },
        {
          key: "description",
          header: "Mô tả",
          cell: (row) => <span className="line-clamp-2 text-muted-foreground">{row.categoryDescription || "—"}</span>,
        },
      ]}
      rowActions={(row) => (
        <Button asChild variant="outline" size="sm">
          <Link href={`/admin/categories/${row.categoryID}`}>Mẫu</Link>
        </Button>
      )}
      toValues={(row) => ({ categoryName: row.categoryName, categoryDescription: row.categoryDescription ?? "" })}
      onSave={(values, editing) =>
        save.mutateAsync({
          id: editing?.categoryID ?? null,
          input: { categoryName: values.categoryName, categoryDescription: values.categoryDescription },
        })
      }
      onDelete={(row) => remove.mutateAsync(row.categoryID)}
    />
  );
}

export function BrandManager() {
  const [search, setSearch] = useState("");
  const [query, setQuery] = useState<{ search?: string; page: number }>({ page: 1 });
  const brands = useAdminBrands(query);
  const { save, remove } = useBrandMutations();

  return (
    <div className="space-y-4">
      <EntityManager<AdminBrand>
        noun="thương hiệu"
        rows={brands.data?.items}
        isLoading={brands.isPending}
        error={brands.error}
        rowKey={(row) => row.id}
        fields={BRAND_FIELDS}
        toolbar={
          <form
            role="search"
            className="flex gap-2"
            onSubmit={(event) => {
              event.preventDefault();
              setQuery({ search: search.trim() || undefined, page: 1 });
            }}
          >
            <Input
              aria-label="Tìm thương hiệu"
              placeholder="Tên thương hiệu"
              value={search}
              onChange={(event) => setSearch(event.target.value)}
            />
            <Button type="submit" variant="outline" size="icon" aria-label="Tìm">
              <Search />
            </Button>
          </form>
        }
        columns={[
          {
            key: "name",
            header: "Tên",
            cell: (row) => (
              <div>
                <p className="font-medium">{row.name}</p>
                {row.websiteUrl ? <p className="text-xs text-muted-foreground">{row.websiteUrl}</p> : null}
              </div>
            ),
          },
          { key: "products", header: "Sản phẩm", align: "right", cell: (row) => formatNumber(row.productCount) },
          {
            key: "status",
            header: "Trạng thái",
            cell: (row) => <Badge tone={row.isActive ? "success" : "neutral"}>{row.isActive ? "Đang dùng" : "Đã tắt"}</Badge>,
          },
        ]}
        toValues={(row) => ({
          name: row.name,
          description: row.description ?? "",
          logoUrl: row.logoUrl ?? "",
          websiteUrl: row.websiteUrl ?? "",
        })}
        onSave={(values, editing) =>
          save.mutateAsync({
            id: editing?.id ?? null,
            input: {
              name: values.name,
              description: values.description,
              logoUrl: values.logoUrl,
              websiteUrl: values.websiteUrl,
            },
          })
        }
        onDelete={(row) => remove.mutateAsync(row.id)}
      />
      {brands.data ? (
        <Pagination
          currentPage={brands.data.currentPage}
          totalPages={brands.data.totalPages}
          onPageChange={(page) => setQuery((current) => ({ ...current, page }))}
        />
      ) : null}
    </div>
  );
}

export function TagManager() {
  const tags = useAdminTags();
  const { save, setActive, remove } = useTagMutations();

  return (
    <EntityManager<AdminTag>
      noun="tag"
      rows={tags.data}
      isLoading={tags.isPending}
      error={tags.error ?? setActive.error}
      rowKey={(row) => row.tagId}
      fields={TAG_FIELDS}
      columns={[
        {
          key: "title",
          header: "Tag",
          cell: (row) => (
            <div>
              <p className="font-medium">{row.title || row.tagCode}</p>
              <p className="text-xs text-muted-foreground">
                {row.tagCode} · /{row.slug}
              </p>
            </div>
          ),
        },
        {
          key: "status",
          header: "Trạng thái",
          cell: (row) => <Badge tone={row.isActive ? "success" : "neutral"}>{row.isActive ? "Đang bật" : "Đã tắt"}</Badge>,
        },
      ]}
      rowActions={(row) => (
        <Button
          variant="outline"
          size="sm"
          loading={setActive.isPending && setActive.variables?.id === row.tagId}
          onClick={() => setActive.mutate({ id: row.tagId, active: !row.isActive })}
        >
          {row.isActive ? "Tắt" : "Bật"}
        </Button>
      )}
      toValues={(row) => ({ title: row.title ?? "", tagCode: row.tagCode, slug: row.slug, description: row.description })}
      onSave={(values, editing) =>
        save.mutateAsync({
          id: editing?.tagId ?? null,
          input: { title: values.title, tagCode: values.tagCode, slug: values.slug, description: values.description },
        })
      }
      onDelete={(row) => remove.mutateAsync(row.tagId)}
    />
  );
}
