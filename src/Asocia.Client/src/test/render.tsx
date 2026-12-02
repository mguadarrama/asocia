import type { ReactNode } from 'react'
import { render } from '@testing-library/react'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { MemoryRouter } from 'react-router'

import { initI18n, type Language } from '@/i18n'

export function createTestQueryClient(): QueryClient {
  return new QueryClient({
    defaultOptions: {
      queries: { retry: false },
      mutations: { retry: false },
    },
  })
}

type RenderOptions = {
  route?: string
  language?: Language
  queryClient?: QueryClient
}

export async function renderWithProviders(ui: ReactNode, options: RenderOptions = {}) {
  const { route = '/', language = 'es', queryClient = createTestQueryClient() } = options

  await initI18n({ language, lookupSettings: false })

  const result = render(
    <QueryClientProvider client={queryClient}>
      <MemoryRouter initialEntries={[route]}>{ui}</MemoryRouter>
    </QueryClientProvider>,
  )

  return { ...result, queryClient }
}
