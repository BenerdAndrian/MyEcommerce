"use client";

import { ChevronDown, History, Pencil, Search } from "lucide-react";
import { useState } from "react";
import { Button } from "@/components/ui/button";
import { Alert, Badge, Skeleton } from "@/components/ui/feedback";
import { Input } from "@/components/ui/input";
import { errorMessage } from "@/lib/api/errors";
import { cn } from "@/lib/cn";
import { formatDateTime, formatUserName } from "@/lib/format";
import { useBusinessSettings, useSettingHistory, useUpdateSetting } from "./settings-api";
import {
  formatSettingValue,
  groupSettings,
  isFlag,
  unitLabel,
  validateSetting,
  type BusinessSetting,
  type SettingGroup,
} from "./settings-rules";

// Màn Cài đặt kinh doanh: mỗi nhóm một khối; nhóm của module tùy chọn (quầy, nhà hàng…) thu gọn mặc định.
// Đổi giá trị bắt buộc ghi lý do; mỗi khóa xem được lịch sử thay đổi.
export function BusinessSettings() {
  const settings = useBusinessSettings();
  const [search, setSearch] = useState("");

  if (settings.isPending) return <Skeleton className="h-96" />;
  if (settings.isError) return <Alert tone="danger" title={errorMessage(settings.error)} />;

  const term = search.trim().toLocaleLowerCase("vi");
  const filtered = term
    ? settings.data.filter((s) => `${s.key} ${s.description}`.toLocaleLowerCase("vi").includes(term))
    : settings.data;
  const groups = groupSettings(filtered);

  return (
    <div className="space-y-6">
      <div className="relative max-w-md">
        <Search className="pointer-events-none absolute left-4 top-1/2 size-4 -translate-y-1/2 text-muted-foreground" />
        <Input
          aria-label="Tìm cài đặt"
          placeholder="Tìm theo mô tả hoặc khóa…"
          value={search}
          onChange={(e) => setSearch(e.target.value)}
          className="pl-10"
        />
      </div>
      {groups.length === 0 ? <p className="text-sm text-muted-foreground">Không có cài đặt phù hợp.</p> : null}
      {groups.map((group) => (
        <GroupBlock key={group.label} group={group} forceOpen={term.length > 0} />
      ))}
    </div>
  );
}

function GroupBlock({ group, forceOpen }: { group: SettingGroup; forceOpen: boolean }) {
  const [open, setOpen] = useState(!group.optional);
  const expanded = open || forceOpen;
  return (
    <section className="rounded-2xl border border-border bg-card">
      <button
        type="button"
        aria-expanded={expanded}
        onClick={() => setOpen(!open)}
        className="flex w-full items-center gap-3 p-5 text-left"
      >
        <h2 className="text-lg font-semibold">{group.label}</h2>
        {group.optional ? <Badge>Module tùy chọn</Badge> : null}
        <span className="text-xs text-muted-foreground">{group.settings.length} cài đặt</span>
        <ChevronDown className={cn("ml-auto size-4 transition-transform", expanded && "rotate-180")} />
      </button>
      {expanded ? (
        <ul className="divide-y divide-border border-t border-border">
          {group.settings.map((setting) => (
            <li key={setting.key}>
              <SettingRow setting={setting} />
            </li>
          ))}
        </ul>
      ) : null}
    </section>
  );
}

function SettingRow({ setting }: { setting: BusinessSetting }) {
  const update = useUpdateSetting();
  const [editing, setEditing] = useState(false);
  const [showHistory, setShowHistory] = useState(false);
  const [value, setValue] = useState(String(setting.value));
  const [reason, setReason] = useState("");
  const [error, setError] = useState<string | null>(null);
  const unit = unitLabel(setting.unit);

  const save = async () => {
    const invalid = validateSetting(setting, value, reason);
    setError(invalid);
    if (invalid) return;
    try {
      await update.mutateAsync({ key: setting.key, value: Number(value), reason });
      setEditing(false);
      setReason("");
    } catch (e) {
      setError(errorMessage(e));
    }
  };

  return (
    <div className="space-y-3 p-5">
      <div className="flex flex-wrap items-start gap-4">
        <div className="min-w-0 flex-1 space-y-1">
          <p className="text-sm">{setting.description}</p>
          <p className="font-mono text-[0.6875rem] text-muted-foreground">{setting.key}</p>
        </div>
        <div className="flex shrink-0 items-center gap-2">
          <span className="text-base font-semibold tabular-nums">{formatSettingValue(setting, setting.value)}</span>
          {setting.isOverridden ? (
            <Badge tone="info" title={`Mặc định: ${formatSettingValue(setting, setting.defaultValue)}`}>
              Đã đổi
            </Badge>
          ) : null}
          <Button
            variant="ghost"
            size="sm"
            aria-label={`Sửa ${setting.key}`}
            onClick={() => {
              setEditing(!editing);
              setValue(String(setting.value));
              setError(null);
            }}
          >
            <Pencil /> Sửa
          </Button>
          <Button
            variant="ghost"
            size="sm"
            aria-label={`Lịch sử ${setting.key}`}
            aria-expanded={showHistory}
            onClick={() => setShowHistory(!showHistory)}
          >
            <History />
          </Button>
        </div>
      </div>

      {editing ? (
        <form
          className="flex flex-wrap items-end gap-3 rounded-xl bg-muted p-3"
          onSubmit={(event) => {
            event.preventDefault();
            void save();
          }}
        >
          {isFlag(setting) ? (
            <div className="flex gap-2" role="radiogroup" aria-label="Giá trị">
              {[1, 0].map((option) => (
                <button
                  key={option}
                  type="button"
                  role="radio"
                  aria-checked={value === String(option)}
                  onClick={() => setValue(String(option))}
                  className={cn(
                    "rounded-full border px-4 py-1.5 text-sm font-medium",
                    value === String(option) ? "border-ink bg-ink text-ink-foreground" : "border-border bg-card",
                  )}
                >
                  {option === 1 ? "Bật" : "Tắt"}
                </button>
              ))}
            </div>
          ) : (
            <label className="space-y-1 text-sm">
              <span className="block font-medium">Giá trị mới{unit ? ` (${unit})` : ""}</span>
              <Input
                inputMode="numeric"
                value={value}
                onChange={(e) => setValue(e.target.value)}
                className="w-40"
                aria-describedby={`${setting.key}-range`}
              />
              <span id={`${setting.key}-range`} className="block text-xs text-muted-foreground">
                {setting.minValue.toLocaleString("vi-VN")} – {setting.maxValue.toLocaleString("vi-VN")} · mặc định{" "}
                {formatSettingValue(setting, setting.defaultValue)}
              </span>
            </label>
          )}
          <label className="min-w-56 flex-1 space-y-1 text-sm">
            <span className="block font-medium">Lý do thay đổi</span>
            <Input
              value={reason}
              maxLength={500}
              onChange={(e) => setReason(e.target.value)}
              placeholder="Vd. theo chính sách mới"
            />
          </label>
          <Button type="submit" size="sm" loading={update.isPending}>
            Lưu
          </Button>
          <Button type="button" variant="ghost" size="sm" onClick={() => setEditing(false)}>
            Hủy
          </Button>
          {error ? (
            <p role="alert" className="w-full text-xs text-danger">
              {error}
            </p>
          ) : null}
        </form>
      ) : null}

      {showHistory ? <SettingHistory setting={setting} /> : null}
    </div>
  );
}

function SettingHistory({ setting }: { setting: BusinessSetting }) {
  const history = useSettingHistory(setting.key, true);
  if (history.isPending) return <Skeleton className="h-12" />;
  if (history.isError) return <Alert tone="danger" title={errorMessage(history.error)} />;
  if (history.data.length === 0)
    return <p className="text-xs text-muted-foreground">Chưa thay đổi lần nào (đang dùng mặc định).</p>;
  return (
    <ol className="space-y-1 border-l border-border pl-3 text-xs">
      {history.data.map((change) => (
        <li key={change.id}>
          <span className="font-medium">
            {formatSettingValue(setting, change.oldValue)} → {formatSettingValue(setting, change.newValue)}
          </span>{" "}
          · {formatDateTime(change.changedAt)}
          {change.changedByUserId ? ` · ${formatUserName(change.changedByUserName, change.changedByUserId)}` : ""}
          {change.reason ? <span className="block text-muted-foreground">{change.reason}</span> : null}
        </li>
      ))}
    </ol>
  );
}
