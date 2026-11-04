import { Skeleton } from "@/components/ui/feedback";
import { cn } from "@/lib/cn";
import { EmptyState } from "./data-display";

// Bảng dữ liệu tổng quát cho mọi danh sách admin: khai báo cột một lần (tiêu đề + cách render ô), bảng lo phần còn lại
// (đang tải → khung chờ, rỗng → EmptyState, cuộn ngang trên điện thoại).
export type Column<T> = {
  key: string;
  header: React.ReactNode;
  cell: (row: T) => React.ReactNode;
  className?: string;
  align?: "left" | "right" | "center";
};

type DataTableProps<T> = {
  columns: Column<T>[];
  rows: T[] | undefined;
  rowKey: (row: T) => string | number;
  isLoading?: boolean;
  emptyTitle?: string;
  emptyDescription?: string;
  onRowClick?: (row: T) => void;
  className?: string;
};

const alignClass = { left: "text-left", right: "text-right", center: "text-center" } as const;

export function DataTable<T>({
  columns,
  rows,
  rowKey,
  isLoading,
  emptyTitle = "Chưa có dữ liệu",
  emptyDescription,
  onRowClick,
  className,
}: DataTableProps<T>) {
  if (!isLoading && rows && rows.length === 0) {
    return <EmptyState title={emptyTitle} description={emptyDescription} />;
  }

  return (
    // relative: nhãn sr-only (position: absolute) trong ô tiêu đề bám vào khung này, không thoát ra làm cả trang tràn ngang
    <div className={cn("relative overflow-x-auto rounded-2xl border border-border bg-card", className)}>
      <table className="w-full text-sm">
        <thead className="bg-muted/70">
          <tr>
            {columns.map((column) => (
              <th
                key={column.key}
                scope="col"
                className={cn(
                  "px-4 py-3 text-xs font-semibold uppercase tracking-wider text-muted-foreground",
                  alignClass[column.align ?? "left"],
                  column.className,
                )}
              >
                {column.header}
              </th>
            ))}
          </tr>
        </thead>
        <tbody className="divide-y divide-border">
          {isLoading || !rows
            ? Array.from({ length: 5 }, (_, index) => (
                <tr key={index}>
                  {columns.map((column) => (
                    <td key={column.key} className="px-4 py-3">
                      <Skeleton className="h-4 w-full" />
                    </td>
                  ))}
                </tr>
              ))
            : rows.map((row) => (
                <tr
                  key={rowKey(row)}
                  onClick={onRowClick ? () => onRowClick(row) : undefined}
                  className={cn(onRowClick && "cursor-pointer hover:bg-muted/40")}
                >
                  {columns.map((column) => (
                    <td
                      key={column.key}
                      className={cn("px-4 py-3", alignClass[column.align ?? "left"], column.className)}
                    >
                      {column.cell(row)}
                    </td>
                  ))}
                </tr>
              ))}
        </tbody>
      </table>
    </div>
  );
}
