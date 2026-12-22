/// <reference types="vitest/config" />
import { defineConfig } from 'vite'
import react from '@vitejs/plugin-react'
import tailwindcss from '@tailwindcss/vite'

export default defineConfig({
  plugins: [react(), tailwindcss()],
  server: {
    proxy: {
      '/api': 'http://localhost:5233',
      '/health': 'http://localhost:5233',
      '/hubs': { target: 'http://localhost:5233', ws: true },
    },
  },
  test: {
    environment: 'jsdom',
  },
})