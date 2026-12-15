import react from '@vitejs/plugin-react'
import { defineConfig } from 'vite'

// Geliştirmede /api ve /health istekleri yerel Doruk.Api'ye yönlendirilir.
const apiHedef = process.env.DORUK_API_URL ?? 'http://localhost:5120'

export default defineConfig({
  plugins: [react()],
  server: {
    proxy: {
      '/api': apiHedef,
      '/health': apiHedef,
    },
  },
})
