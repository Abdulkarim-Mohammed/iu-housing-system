import { defineConfig } from 'vite'
import react from '@vitejs/plugin-react'

export default defineConfig({
  plugins: [react()],
  server: { proxy: { '/api': 'http://localhost:5080' } },
  // الخلفية تقدم الواجهة المبنية من نفس العنوان
  build: { outDir: '../api/Housing.Api/wwwroot', emptyOutDir: true, assetsInlineLimit: 0 },
})
