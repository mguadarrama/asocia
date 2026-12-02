import { StrictMode, type ReactNode } from 'react'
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
  /** StrictMode tiene que envolver todo el árbol para duplicar los efectos. */
  strict?: boolean
}

export async function renderWithProviders(ui: ReactNode, options: RenderOptions = {}) {
  const {
    route = '/',
    language = 'es',
    queryClient = createTestQueryClient(),
    strict = false,
  } = options

  await initI18n({ language, lookupSettings: false })

  const tree = (
    <QueryClientProvider client={queryClient}>
      <MemoryRouter initialEntries={[route]}>{ui}</MemoryRouter>
    </QueryClientProvider>
  )

  const result = render(strict ? <StrictMode>{tree}</StrictMode> : tree)

  return { ...result, queryClient }
}
