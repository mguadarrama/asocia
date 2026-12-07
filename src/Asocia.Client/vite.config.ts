import { fileURLToPath, URL } from 'node:url'
import react from '@vitejs/plugin-react'
import tailwindcss from '@tailwindcss/vite'
import { defineConfig } from 'vitest/config'
import { VitePWA } from 'vite-plugin-pwa'

const apiTarget = 'http://localhost:5000'

// Trozos estables de las librerías: el navegador los guarda entre versiones y
// solo baja el código de las pantallas que se visitan.
const VENDOR_CHUNKS: { chunk: string; packages?: string[]; scopes?: string[] }[] = [
  { chunk: 'vendor-react', packages: ['react', 'react-dom', 'react-router', 'scheduler'] },
  { chunk: 'vendor-query', scopes: ['@tanstack'] },
  { chunk: 'vendor-radix', packages: ['radix-ui'], scopes: ['@radix-ui'] },
  { chunk: 'vendor-i18n', packages: ['i18next', 'react-i18next'] },
  { chunk: 'vendor-icons', packages: ['lucide-react'] },
]

function manualChunks(id: string): string | undefined {
  // En Windows el id puede venir con "\"; los paquetes siempre con "/".
  const path = id.replace(/\\/g, '/')

  // Las traducciones son datos estáticos (y grandes): en su propio trozo,
  // que también se guarda entre versiones.
  if (path.includes('/src/locales/')) {
    return 'locales'
  }

  const match = path.match(/\/node_modules\/(?:(@[^/]+)\/)?([^/]+)\//)
  if (!match) {
    return undefined
  }

  const scope = match[1]
  const name = match[2]

  for (const { chunk, packages = [], scopes = [] } of VENDOR_CHUNKS) {
    if (packages.includes(name) || (scope !== undefined && scopes.includes(scope))) {
      return chunk
    }
  }

  return undefined
}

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
    rollupOptions: {
      output: { manualChunks },
    },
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
