import { describe, expect, it } from 'vitest'
import { fireEvent, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'

import { i18n } from '@/i18n'
import { ImportPage } from '@/features/banking/ImportPage'
import { formatDateTime } from '@/features/banking/format'
import {
  inventedAccounts,
  inventedImportResult,
  withCsrf,
} from '@/features/banking/testFixtures'
import type { BankStatementImport } from '@/features/banking/types'
import { renderWithProviders } from '@/test/render'
import { installFetch, jsonResponse, problemResponse, requestsTo } from '@/test/fetch'

function t(key: string, options?: Record<string, unknown>) {
  return i18n.t(key, { ns: 'banking', ...options })
}

function mockImportApi(options?: {
  result?: BankStatementImport
  formatError?: boolean
}) {
  return installFetch(
    withCsrf(async (request) => {
      const path = new URL(request.url).pathname
      if (path === '/api/v1/bank-accounts' && request.method === 'GET') {
        return jsonResponse(inventedAccounts)
      }

      if (path === '/api/v1/bank-statements' && request.method === 'POST') {
        if (options?.formatError) {
          return new Response(
            JSON.stringify({
              status: 400,
              code: 'banking.statement_missing_column',
              row: 4,
            }),
            {
              status: 400,
              headers: { 'content-type': 'application/problem+json' },
            },
          )
        }

        return jsonResponse(options?.result ?? inventedImportResult)
      }

      return problemResponse(404, 'not_found')
    }),
  )
}

function inventedFile(name = 'extracto-octubre.xls'): File {
  return new File(['contenido inventado'], name, {
    type: 'application/vnd.ms-excel',
  })
}

describe('ImportPage', () => {
  it('pinta el formulario con las cuentas', async () => {
    mockImportApi()

    await renderWithProviders(<ImportPage />, { route: '/banking/import' })

    expect(await screen.findByLabelText(t('Import_File'))).toBeInTheDocument()
    expect(
      await screen.findByRole('option', { name: /Cuenta de la asociación/ }),
    ).toBeInTheDocument()
  })

  it('envía el fichero, la cuenta y las fechas en el formulario', async () => {
    const fetchMock = mockImportApi()
    const user = userEvent.setup()

    await renderWithProviders(<ImportPage />, { route: '/banking/import' })

    await screen.findByRole('option', { name: /Cuenta de la asociación/ })
    await user.upload(screen.getByLabelText(t('Import_File')), inventedFile())
    await user.selectOptions(screen.getByLabelText(t('Import_Account')), '1')
    fireEvent.change(screen.getByLabelText(t('Import_FromDate')), {
      target: { value: '2026-10-01' },
    })
    fireEvent.change(screen.getByLabelText(t('Import_ToDate')), {
      target: { value: '2026-10-31' },
    })

    await user.click(screen.getByRole('button', { name: t('Action_Import') }))

    await waitFor(() => {
      expect(requestsTo(fetchMock, '/api/v1/bank-statements')).toHaveLength(1)
    })

    const request = requestsTo(fetchMock, '/api/v1/bank-statements')[0]
    expect(request.headers.get('content-type')).toContain('multipart/form-data')
    const body = await request.text()
    expect(body).toContain('name="file"')
    expect(body).toContain('name="accountId"')
    expect(body).toContain('2026-10-01')
    expect(body).toContain('2026-10-31')

    expect(
      await screen.findByText(
        t('Result_NewAndDuplicates', {
          p0: inventedImportResult.newRows,
          p1: inventedImportResult.duplicateRows,
        }),
      ),
    ).toBeInTheDocument()
  })

  it('no envía nada sin fichero y avisa en el campo', async () => {
    const fetchMock = mockImportApi()
    const user = userEvent.setup()

    await renderWithProviders(<ImportPage />, { route: '/banking/import' })

    await user.click(screen.getByRole('button', { name: t('Action_Import') }))

    expect(await screen.findByText(t('Error_NoFile'))).toBeInTheDocument()
    expect(requestsTo(fetchMock, '/api/v1/bank-statements')).toHaveLength(0)
  })

  it('traduce el error de formato y enseña la fila', async () => {
    mockImportApi({ formatError: true })
    const user = userEvent.setup()

    await renderWithProviders(<ImportPage />, { route: '/banking/import' })

    await user.upload(screen.getByLabelText(t('Import_File')), inventedFile())
    await user.click(screen.getByRole('button', { name: t('Action_Import') }))

    const detail = i18n.t('errors.banking.statement_missing_column', { ns: 'common' })
    expect(
      await screen.findByText(t('Error_Format', { p0: 4, p1: detail })),
    ).toBeInTheDocument()
  })

  it('avisa cuando el fichero ya se había importado', async () => {
    mockImportApi({
      result: {
        ...inventedImportResult,
        outcome: 'AlreadyImported',
        newRows: 0,
        duplicateRows: 30,
      },
    })
    const user = userEvent.setup()

    await renderWithProviders(<ImportPage />, { route: '/banking/import' })

    await user.upload(screen.getByLabelText(t('Import_File')), inventedFile())
    await user.click(screen.getByRole('button', { name: t('Action_Import') }))

    expect(
      await screen.findByText(
        t('Result_AlreadyImported', {
          p0: formatDateTime('2026-10-03T09:15:00Z', 'es'),
        }),
      ),
    ).toBeInTheDocument()
  })
})
