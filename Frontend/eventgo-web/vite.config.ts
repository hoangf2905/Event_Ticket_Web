import path from "path";
import { defineConfig } from "vite";
import react from "@vitejs/plugin-react";
import tailwindcss from "@tailwindcss/vite";

export default defineConfig({
  plugins: [react(), tailwindcss()],
  resolve: {
    alias: {
      "@": path.resolve(__dirname, "./src"),
    },
  },
  server: {
    port: 5173,
    strictPort: true,
    // Mở bản dev cho thiết bị khác (điện thoại) qua Cloudflare quick tunnel:
    //   cloudflared tunnel --url http://localhost:5173
    // và đặt VITE_API_BASE_URL=/api trong .env.local để API đi qua proxy dưới đây.
    // Không đặt biến đó thì frontend vẫn gọi thẳng http://localhost:5248/api như cũ.
    allowedHosts: [".trycloudflare.com"],
    proxy: {
      "/api": {
        target: "http://localhost:5248",
        xfwd: true,
      },
    },
  },
});