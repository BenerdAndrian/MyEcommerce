import type { NextConfig } from "next";

// Máy chủ ảnh được phép tối ưu qua next/image (ảnh sản phẩm do backend lưu trên Cloudinary).
// Đổi nơi lưu ảnh → đặt IMAGE_REMOTE_HOSTS="host1,host2" lúc build, không sửa code.
const imageHosts = (process.env.IMAGE_REMOTE_HOSTS ?? "res.cloudinary.com")
  .split(",")
  .map((host) => host.trim())
  .filter(Boolean);

const nextConfig: NextConfig = {
  cacheComponents: true,
  // Không tự sinh AGENTS.md khi chạy `next dev`
  agentRules: false,
  partialPrefetching: true,
  // Cho component ảnh biết host nào được tối ưu; ảnh từ host khác vẫn hiện (không tối ưu) thay vì làm lỗi trang
  env: { IMAGE_REMOTE_HOSTS: imageHosts.join(",") },
  images: {
    remotePatterns: imageHosts.map((hostname) => ({ protocol: "https", hostname })),
  },
  turbopack: {
    rules: {
      "*.css": {
        loaders: ["@tailwindcss/turbopack"],
        as: "*.css",
      },
    },
  },
};

export default nextConfig;
