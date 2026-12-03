import { describe, expect, it } from 'vitest'
import { screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'

import { i18n } from '@/i18n'
import { MemberImportPage } from '@/features/members/MemberImportPage'
import { meWithRoles, withCsrf } from '@/features/members/testFixtures'
import type { MemberImportPreview } from '@/features/members/types'
import { renderWithProviders } from '@/test/render'
import {
  installFetch,
  jsonResponse,
  problemResponse,
  requestsTo,
} from '@/test/fetch'

function t(key: string, options?: Record<string, unknown>) {
  return i18n.t(key, { ns: 'members', ...options })
}

const inventedPreview: MemberImportPreview = {
  validRows: [
    {
      lineNumber: 2,
      memberNumber: 12,
      firstName: 'Júlia',
      lastName: 'Ferrer Casals',
      email: 'socia1@example.org',
      alias: null,
    },
  ],
  errorRows: [
    {
      lineNumber: 3,
      values: ['13', 'Pau'],
      errors: [{ field: 'email', code: 'invalid_email' }],
    },
  ],
  ignoredColumns: ['BirthDate'],
  token: 'token123',
}

function mockImportApi(options?: { previewError?: Response }) {
  return installFetch(
    withCsrf(async (request) => {
      const path = new URL(request.url).pathname

      if (path === '/api/v1/me') {
        return jsonResponse(meWithRoles(['Secretary']))
      }

      if (path === '/api/v1/members/imports/preview') {
        return options?.previewError ?? jsonResponse(inventedPreview)
      }

      if (path === '/api/v1/members/imports/token123/commit') {
        return jsonResponse({ imported: 1, skipped: 1 })
      }

      return problemResponse(404, 'not_found')
    }),
  )
}

async function uploadFile(user: ReturnType<typeof userEvent.setup>) {
  const file = new File(['MemberNumber;FirstName\n12;Júlia\n'], 'socios.csv', {
    type: 'text/csv',
  })
  await user.upload(screen.getByLabelText(t('Field_File')), file)
}

describe('MemberImportPage', () => {
  it('sube el fichero, enseña la vista previa y confirma la importación', async () => {
    const fetchMock = mockImportApi()
    const user = userEvent.setup()

    await renderWithProviders(<MemberImportPage />, { route: '/members/import' })

    await uploadFile(user)
    await user.click(screen.getByRole('button', { name: t('Action_Preview') }))

    expect(
      await screen.findByRole('heading', { name: t('Import_PreviewTitle') }),
    ).toBeInTheDocument()
    expect(screen.getByText(t('Import_ValidCount', { p0: 1 }))).toBeInTheDocument()
    expect(screen.getByText(t('Import_ErrorCount', { p0: 1 }))).toBeInTheDocument()
    expect(
      screen.getByText(t('Import_IgnoredColumns', { p0: 'BirthDate' })),
    ).toBeInTheDocument()
    expect(
      screen.getByText(
        `${t('Field_Email')}: ${i18n.t('errors.validation.invalid_email', { ns: 'common' })}`,
      ),
    ).toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: t('Action_ConfirmImport') }))

    expect(
      await screen.findByText(t('Import_Result', { p0: 1, p1: 1 })),
    ).toBeInTheDocument()

    await waitFor(() => {
      expect(
        requestsTo(fetchMock, '/api/v1/members/imports/token123/commit'),
      ).toHaveLength(1)
    })
  })

  it('traduce el error de la API al leer el CSV', async () => {
    mockImportApi({ previewError: problemResponse(400, 'members.empty_file') })
    const user = userEvent.setup()

    await renderWithProviders(<MemberImportPage />, { route: '/members/import' })

    await uploadFile(user)
    await user.click(screen.getByRole('button', { name: t('Action_Preview') }))

    expect(
      await screen.findByText(i18n.t('errors.members.empty_file', { ns: 'common' })),
    ).toBeInTheDocument()
  })
})
