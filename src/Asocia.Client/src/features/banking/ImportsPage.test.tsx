import { describe, expect, it } from 'vitest'
import { screen } from '@testing-library/react'

import { i18n } from '@/i18n'
import { ImportsPage } from '@/features/banking/ImportsPage'
import { inventedImports, withCsrf } from '@/features/banking/testFixtures'
import type { BankStatementImportList } from '@/features/banking/types'
import { renderWithProviders } from '@/test/render'
import { installFetch, jsonResponse, problemResponse } from '@/test/fetch'

function t(key: string, options?: Record<string, unknown>) {
  return i18n.t(key, { ns: 'banking', ...options })
}

function mockImportsApi(options?: { imports?: BankStatementImportList; error?: boolean }) {
  return installFetch(
    withCsrf(async (request) => {
      const path = new URL(request.url).pathname
      if (path === '/api/v1/bank-statements') {
        if (options?.error) {
          return problemResponse(500, 'internal.error')
        }

        return jsonResponse(options?.imports ?? inventedImports)
      }

      return problemResponse(404, 'not_found')
    }),
  )
}

describe('ImportsPage', () => {
  it('pinta el historial de importaciones', async () => {
    mockImportsApi()

    await renderWithProviders(<ImportsPage />, { route: '/banking/imports' })

    expect((await screen.findAllByText('extracto-octubre.xls')).length).toBeGreaterThan(0)
    expect((screen.getAllByText('Marta Puig')).length).toBeGreaterThan(0)
    expect((screen.getAllByText('Cuenta de la asociación')).length).toBeGreaterThan(0)
  })

  it('muestra el estado vacío', async () => {
    mockImportsApi({ imports: { items: [] } })

    await renderWithProviders(<ImportsPage />, { route: '/banking/imports' })

    expect(await screen.findByText(t('Imports_Empty'))).toBeInTheDocument()
  })

  it('traduce el error de la API y permite reintentar', async () => {
    mockImportsApi({ error: true })

    await renderWithProviders(<ImportsPage />, { route: '/banking/imports' })

    expect(
      await screen.findByText(i18n.t('errors.internal.error', { ns: 'common' })),
    ).toBeInTheDocument()
    expect(
      screen.getByRole('button', { name: i18n.t('Common_Retry', { ns: 'common' }) }),
    ).toBeInTheDocument()
  })
})
