import type { NextConfig } from "next";

const nextConfig: NextConfig = {
  cacheComponents: true,
  // Không tự sinh AGENTS.md khi chạy `next dev`
  agentRules: false,
  partialPrefetching: true,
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
