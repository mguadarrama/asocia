import { fileURLToPath, URL } from 'node:url'
import react from '@vitejs/plugin-react'
import tailwindcss from '@tailwindcss/vite'
import { defineConfig } from 'vitest/config'
import { VitePWA } from 'vite-plugin-pwa'

const apiTarget = 'http://localhost:5000'

export default defineConfig(({ mode }) => ({
  base: '/app/',
  plugins: [
    react(),
    tailwindcss(),
    VitePWA({
      // En los tests no hace falta el service worker y ralentiza la suite.
      disable: mode === 'test',
      registerType: 'autoUpdate',
      includeAssets: ['icons/asocia.svg', 'icons/icon-192.png', 'icons/icon-512.png'],
      manifest: {
        name: 'Asocia',
        short_name: 'Asocia',
        description: 'Gestión de asociaciones sin ánimo de lucro',
        lang: 'es',
        start_url: '/app/',
        scope: '/app/',
        display: 'standalone',
        background_color: '#ffffff',
        theme_color: '#171717',
        icons: [
          {
            src: 'icons/icon-192.png',
            sizes: '192x192',
            type: 'image/png',
            purpose: 'any',
          },
          {
            src: 'icons/icon-512.png',
            sizes: '512x512',
            type: 'image/png',
            purpose: 'any',
          },
          {
            src: 'icons/asocia.svg',
            sizes: 'any',
            type: 'image/svg+xml',
            purpose: 'any',
          },
        ],
      },
      workbox: {
        // La app no guarda datos para usar sin conexión: la API nunca se cachea.
        navigateFallbackDenylist: [/^\/api\//, /^\/openapi\//],
        runtimeCaching: [],
      },
      devOptions: {
        enabled: false,
      },
    }),
  ],
  resolve: {
    alias: {
      '@': fileURLToPath(new URL('./src', import.meta.url)),
    },
  },
  build: {
    outDir: '../Asocia.Web/wwwroot/app',
    emptyOutDir: true,
  },
  server: {
    port: 5173,
    proxy: {
      '/api': apiTarget,
      '/openapi': apiTarget,
      '/Auth': apiTarget,
    },
  },
  test: {
    environment: 'jsdom',
    setupFiles: ['./src/test/setup.ts'],
    include: ['src/**/*.test.{ts,tsx}'],
    css: false,
    restoreMocks: true,
    testTimeout: 15_000,
  },
}))
