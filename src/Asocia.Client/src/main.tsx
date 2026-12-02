import { StrictMode } from 'react'
import { createRoot } from 'react-dom/client'
import { BrowserRouter } from 'react-router'
import { QueryClientProvider } from '@tanstack/react-query'

import { App } from '@/App'
import { queryClient } from '@/api/queryClient'
import { initI18n } from '@/i18n'
import '@/index.css'

async function bootstrap() {
  await initI18n()

  const container = document.getElementById('root')
  if (!container) {
    throw new Error('root_not_found')
  }

  createRoot(container).render(
    <StrictMode>
      <QueryClientProvider client={queryClient}>
        <BrowserRouter basename="/app">
          <App />
        </BrowserRouter>
      </QueryClientProvider>
    </StrictMode>,
  )
}

void bootstrap()
