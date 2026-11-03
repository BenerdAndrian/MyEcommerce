import { clsx, type ClassValue } from "clsx";
import { twMerge } from "tailwind-merge";

// Ghép class Tailwind: điều kiện (clsx) + class sau thắng class trước khi trùng thuộc tính (twMerge).
// Nhờ vậy component nhận `className` từ ngoài để tùy biến mà không phải sửa component.
export function cn(...inputs: ClassValue[]) {
  return twMerge(clsx(inputs));
}
