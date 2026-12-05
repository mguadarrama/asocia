import { describe, expect, it } from 'vitest'
import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'

import { i18n } from '@/i18n'
import { DocumentsPage } from '@/features/ledger/DocumentsPage'
import { SupportingDocumentsButton } from '@/features/ledger/SupportingDocumentsPanel'
import { mockLedgerApi } from '@/features/ledger/testFixtures'
import { emptyResponse, jsonResponse, problemResponse, requestsTo } from '@/test/fetch'
import { renderWithProviders } from '@/test/render'
import type { Role } from '@/api/me'
import type { SupportingDocument } from '@/features/ledger/types'

function t(key: string, options?: Record<string, unknown>) {
  return i18n.t(key, { ns: 'ledger', ...options })
}

const inventedDocument: SupportingDocument = {
  id: 7,
  originalFileName: 'factura-ferreteria.pdf',
  contentType: 'application/pdf',
  sizeBytes: 2048,
  uploadedAtUtc: '2027-03-10T09:00:00Z',
  uploadedBy: 'Marta Puig',
  source: 'Manual',
  senderEmail: null,
  notes: null,
  amount: 42.5,
  date: '2027-03-10',
  status: 'Pending',
  bankTransactionId: null,
  cashEntryId: null,
  targetDate: null,
  targetAmount: null,
  targetLabel: null,
}

const inventedProposal = {
  kind: 'BankTransaction' as const,
  id: 12,
  date: '2027-03-11',
  amount: -42.5,
  concept: 'COMPRA - FERRETERIA',
  accountName: 'Cuenta principal',
  hasSupportingDocuments: false,
}

function mockDocumentsApi(options?: {
  pending?: SupportingDocument[]
  onLink?: () => void
  roles?: Role[]
}) {
  const pending = options?.pending ?? [inventedDocument]

  return mockLedgerApi(async (request) => {
    const url = new URL(request.url)
    const path = url.pathname
    const method = request.method

    if (path === '/api/v1/documents/pending' && method === 'GET') {
      return jsonResponse({ items: pending })
    }

    if (path === '/api/v1/documents/7/proposals' && method === 'GET') {
      return jsonResponse({ items: [inventedProposal] })
    }

    if (path === '/api/v1/documents/7/bank-transaction' && method === 'POST') {
      options?.onLink?.()
      return jsonResponse({
        ...inventedDocument,
        status: 'Linked',
        bankTransactionId: inventedProposal.id,
      })
    }

    if (path === '/api/v1/documents/7' && method === 'DELETE') {
      return emptyResponse(204)
    }

    if (path === '/api/v1/documents' && method === 'POST') {
      return jsonResponse({ ...inventedDocument, id: 8 }, 201)
    }

    return problemResponse(404, 'documents.not_found')
  }, options?.roles)
}

function mockTargetApi() {
  return mockLedgerApi(async (request) => {
    const url = new URL(request.url)
    if (url.pathname === '/api/v1/documents' && request.method === 'GET') {
      return jsonResponse({ items: [inventedDocument] })
    }

    return problemResponse(404, 'documents.not_found')
  })
}

describe('DocumentsPage', () => {
  it('pinta los pendientes con su propuesta de movimiento', async () => {
    mockDocumentsApi()

    await renderWithProviders(<DocumentsPage />, { route: '/ledger/documents' })

    expect(
      screen.getByRole('heading', { level: 1, name: t('Documents_Title') }),
    ).toBeInTheDocument()
    expect(await screen.findByText('factura-ferreteria.pdf')).toBeInTheDocument()
    expect(await screen.findByText(t('Documents_Proposal_Title'))).toBeInTheDocument()
    expect(screen.getByText(/COMPRA - FERRETERIA/)).toBeInTheDocument()
    expect(
      screen.getByRole('link', { name: t('Documents_Action_Download') }),
    ).toHaveAttribute('href', '/api/v1/documents/7/file')
  })

  it('distingue los justificantes que llegaron por email y su remitente', async () => {
    mockDocumentsApi({
      pending: [
        {
          ...inventedDocument,
          id: 9,
          source: 'Email',
          uploadedBy: null,
          senderEmail: 'facturas@example.org',
          notes: 'Factura de marzo',
        },
      ],
    })

    await renderWithProviders(<DocumentsPage />, { route: '/ledger/documents' })

    expect(await screen.findByText(t('Documents_Source_Email'))).toBeInTheDocument()
    expect(screen.getByText(/facturas@example\.org/)).toBeInTheDocument()
    expect(screen.getByText('Factura de marzo')).toBeInTheDocument()
  })

  it('al confirmar la propuesta vincula el justificante', async () => {
    const user = userEvent.setup()
    let linked = false
    mockDocumentsApi({ onLink: () => (linked = true) })

    await renderWithProviders(<DocumentsPage />, { route: '/ledger/documents' })

    await user.click(
      await screen.findByRole('button', { name: t('Documents_Proposal_Confirm') }),
    )

    await waitFor(() => expect(linked).toBe(true))
  })

  it('sin permiso de tesorería solo deja consultar y descargar', async () => {
    mockDocumentsApi({ roles: ['Secretary'] })

    await renderWithProviders(<DocumentsPage />, { route: '/ledger/documents' })

    expect(await screen.findByText('factura-ferreteria.pdf')).toBeInTheDocument()
    expect(
      screen.getByRole('link', { name: t('Documents_Action_Download') }),
    ).toBeInTheDocument()
    expect(
      screen.queryByRole('button', { name: t('Documents_Action_Delete') }),
    ).not.toBeInTheDocument()
    expect(
      screen.queryByRole('button', { name: t('Documents_Upload_Submit') }),
    ).not.toBeInTheDocument()
    expect(screen.getByText(t('Documents_ReadOnly'))).toBeInTheDocument()
  })

  it('el botón del clip abre los justificantes del movimiento', async () => {
    const user = userEvent.setup()
    mockTargetApi()

    await renderWithProviders(
      <SupportingDocumentsButton target={{ kind: 'bank', id: 12 }} count={1} />,
      { route: '/banking' },
    )

    await user.click(screen.getByRole('button', { name: t('Documents_Open', { p0: 1 }) }))

    const dialog = await screen.findByRole('dialog')
    expect(within(dialog).getByText('factura-ferreteria.pdf')).toBeInTheDocument()
    expect(
      within(dialog).getByRole('link', { name: t('Documents_Action_Download') }),
    ).toHaveAttribute('href', '/api/v1/documents/7/file')
  })

  it('sube un fichero desde el formulario', async () => {
    const user = userEvent.setup()
    const mock = mockDocumentsApi()

    await renderWithProviders(<DocumentsPage />, { route: '/ledger/documents' })

    await screen.findByText(t('Documents_Upload_Title'))
    const input = document.querySelector<HTMLInputElement>('#documents-file')
    expect(input).not.toBeNull()
    const file = new File(['%PDF-1.7'], 'ticket.pdf', { type: 'application/pdf' })
    await user.upload(input!, file)
    await user.click(
      screen.getByRole('button', { name: t('Documents_Upload_Submit') }),
    )

    await waitFor(() =>
      expect(
        requestsTo(mock, '/api/v1/documents').filter(
          (request) => request.method === 'POST',
        ),
      ).toHaveLength(1),
    )
  })
})
