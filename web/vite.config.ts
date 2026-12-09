import tailwindcss from '@tailwindcss/vite'
import react from '@vitejs/plugin-react'
import { defineConfig } from 'vite'

// En desarrollo, /api se reenvía a la API de .NET: el navegador ve un solo origen,
// por lo que la cookie HttpOnly del refresh token funciona sin configurar CORS.
export default defineConfig({
  plugins: [react(), tailwindcss()],
  server: {
    port: 5173,
    proxy: {
      '/api': { target: process.env.VITE_API_TARGET ?? 'http://localhost:5295', changeOrigin: false },
      // Tiempo real (SignalR): incluye la actualización a WebSocket.
      '/hubs': { target: process.env.VITE_API_TARGET ?? 'http://localhost:5295', changeOrigin: false, ws: true },
    },
  },
  build: {
    sourcemap: false,
    target: 'es2023',
  },
})
