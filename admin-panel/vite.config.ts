import { defineConfig } from "@lovable.dev/vite-tanstack-config";

export default defineConfig({
  nitro: false,
  tanstackStart: {
    spa: {
      enabled: true,
      prerender: {
        outputPath: "/index.html",
      },
    },
  },
  vite: {
    server: {
      proxy: {
        "/api": {
          target: "http://localhost:5000",
          changeOrigin: true,
        },
        "/hubs": {
          target: "http://localhost:5000",
          ws: true,
          changeOrigin: true,
        },
        "/health": {
          target: "http://localhost:5000",
          changeOrigin: true,
        },
      },
    },
  },
});
