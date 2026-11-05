// Ảnh đại diện: chặn sớm file sai loại / quá lớn trước khi tải lên. Luật thật ở backend
// (CloudStorageService.EnsureSupportedImage + UserAvatarRules, giới hạn UserAvatar:MaxBytes mặc định 2 MB) — backend vẫn báo lỗi nếu cấu hình khác.
export const AVATAR_TYPES = ["image/jpeg", "image/png", "image/webp", "image/gif"] as const;
export const AVATAR_MAX_BYTES = 2 * 1024 * 1024;

export function avatarFileBlocker(file: { type: string; size: number }, maxBytes = AVATAR_MAX_BYTES): string | null {
  if (!(AVATAR_TYPES as readonly string[]).includes(file.type)) return "Chọn ảnh JPEG, PNG, WebP hoặc GIF.";
  if (file.size <= 0) return "Chọn một ảnh.";
  if (file.size > maxBytes) return `Ảnh đại diện tối đa ${Math.round((maxBytes / (1024 * 1024)) * 10) / 10} MB.`;
  return null;
}
