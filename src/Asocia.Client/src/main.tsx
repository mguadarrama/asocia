import { StrictMode } from 'react'
import { createRoot } from 'react-dom/client'
import { BrowserRouter } from 'react-router'
import { QueryClientProvider } from '@tanstack/react-query'

import { App } from '@/App'
import { queryClient } from '@/api/queryClient'
import { initI18n } from '@/i18n'
import '@/index.css'

// La app de Vite vive bajo /app. El servidor sirve el mismo index.html en
// "/" para la portada pública: el basename se elige según la ruta para que
// React Router pinte la portada fuera de la intranet.
function isIntranetPath(pathname: string): boolean {
  return pathname === '/app' || pathname.startsWith('/app/')
}

async function bootstrap() {
  await initI18n()

  const container = document.getElementById('root')
  if (!container) {
    throw new Error('root_not_found')
  }

  const publicHome = !isIntranetPath(window.location.pathname)

  createRoot(container).render(
    <StrictMode>
      <QueryClientProvider client={queryClient}>
        <BrowserRouter basename={publicHome ? '/' : '/app'}>
          <App publicHome={publicHome} />
        </BrowserRouter>
      </QueryClientProvider>
    </StrictMode>,
  )
}

void bootstrap()
