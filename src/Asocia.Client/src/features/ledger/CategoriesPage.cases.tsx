import { describe, expect, it } from 'vitest'
import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'

import { i18n } from '@/i18n'
import { CategoriesPage } from '@/features/ledger/CategoriesPage'
import { inventedCategoryList, mockLedgerApi } from '@/features/ledger/testFixtures'
import { renderWithProviders } from '@/test/render'
import { emptyResponse, jsonResponse, problemResponse, requestsTo } from '@/test/fetch'

function t(key: string, options?: Record<string, unknown>) {
  return i18n.t(key, { ns: 'ledger', ...options })
}

function mockCategoriesApi(options?: { list?: typeof inventedCategoryList; error?: boolean }) {
  return mockLedgerApi(async (request) => {
    const path = new URL(request.url).pathname

    if (path === '/api/v1/ledger-categories' && request.method === 'GET') {
      if (options?.error) {
        return problemResponse(500, 'internal.error')
      }

      return jsonResponse(options?.list ?? inventedCategoryList)
    }

    if (path === '/api/v1/ledger-categories' && request.method === 'POST') {
      return jsonResponse(
        { id: 9, name: 'Luz', kind: 'Expense', sortOrder: 4, isActive: true },
        201,
      )
    }

    if (path === '/api/v1/ledger-categories/4/toggle-active') {
      return emptyResponse(204)
    }

    if (path === '/api/v1/ledger-categories/1' && request.method === 'PUT') {
      return jsonResponse({ id: 1, name: 'Cuotas nuevas', kind: 'Income', sortOrder: 1, isActive: true })
    }

    return problemResponse(404, 'not_found')
  })
}

describe('CategoriesPage', () => {
  it('pinta las categorías con su tipo y su estado', async () => {
    mockCategoriesApi()

    await renderWithProviders(<CategoriesPage />, { route: '/ledger/categories' })

    expect((await screen.findAllByText('Mantenimiento')).length).toBeGreaterThan(0)
    expect((screen.getAllByText(t('Kind_Expense'))).length).toBeGreaterThan(0)
    expect((screen.getAllByText(t('Status_Active'))).length).toBeGreaterThan(0)
    expect((screen.getAllByText(t('Status_Inactive'))).length).toBeGreaterThan(0)
  })

  it('muestra el estado vacío', async () => {
    mockCategoriesApi({ list: { items: [] } })

    await renderWithProviders(<CategoriesPage />, { route: '/ledger/categories' })

    expect(await screen.findByText(t('Categories_Empty'))).toBeInTheDocument()
  })

  it('traduce el error de la API y permite reintentar', async () => {
    mockCategoriesApi({ error: true })

    await renderWithProviders(<CategoriesPage />, { route: '/ledger/categories' })

    expect(
      await screen.findByText(i18n.t('errors.internal.error', { ns: 'common' })),
    ).toBeInTheDocument()
    expect(
      screen.getByRole('button', { name: i18n.t('Common_Retry', { ns: 'common' }) }),
    ).toBeInTheDocument()
  })

  it('crea una categoría con su tipo', async () => {
    const fetchMock = mockCategoriesApi()
    const user = userEvent.setup()

    await renderWithProviders(<CategoriesPage />, { route: '/ledger/categories' })
    await screen.findAllByText('Mantenimiento')

    await user.click(screen.getByRole('button', { name: t('Action_Create') }))
    const dialog = await screen.findByRole('dialog')
    await user.type(within(dialog).getByLabelText(t('Categories_Form_Name')), 'Luz')
    await user.selectOptions(within(dialog).getByLabelText(t('Categories_Form_Kind')), 'Expense')
    await user.click(within(dialog).getByRole('button', { name: t('Action_Save') }))

    await waitFor(() => {
      expect(
        requestsTo(fetchMock, '/api/v1/ledger-categories').filter(
          (request) => request.method === 'POST',
        ).length,
      ).toBe(1)
    })

    const post = requestsTo(fetchMock, '/api/v1/ledger-categories').find(
      (request) => request.method === 'POST',
    )!
    expect(await post.json()).toEqual({
      name: 'Luz',
      kind: 'Expense',
      sortOrder: null,
      isActive: true,
    })
  })

  it('edita una categoría sin cambiar su tipo', async () => {
    const fetchMock = mockCategoriesApi()
    const user = userEvent.setup()

    await renderWithProviders(<CategoriesPage />, { route: '/ledger/categories' })
    await screen.findAllByText('Cuotas')

    await user.click(screen.getAllByRole('button', { name: t('Action_Edit') })[0])
    const dialog = await screen.findByRole('dialog')
    expect(within(dialog).queryByLabelText(t('Categories_Form_Kind'))).not.toBeInTheDocument()
    expect(within(dialog).getByText(t('Categories_Form_KindLocked'))).toBeInTheDocument()
    const name = within(dialog).getByLabelText(t('Categories_Form_Name'))
    await user.clear(name)
    await user.type(name, 'Cuotas nuevas')
    await user.click(within(dialog).getByRole('button', { name: t('Action_Save') }))

    await waitFor(() => {
      const puts = requestsTo(fetchMock, '/api/v1/ledger-categories/1').filter(
        (request) => request.method === 'PUT',
      )
      expect(puts.length).toBe(1)
    })

    const put = requestsTo(fetchMock, '/api/v1/ledger-categories/1').find(
      (request) => request.method === 'PUT',
    )!
    expect(await put.json()).toEqual({
      name: 'Cuotas nuevas',
      sortOrder: 1,
      isActive: true,
    })
  })

  it('activa o desactiva una categoría sin borrarla', async () => {
    const fetchMock = mockCategoriesApi()
    const user = userEvent.setup()

    await renderWithProviders(<CategoriesPage />, { route: '/ledger/categories' })
    await screen.findAllByText('Traspaso')

    await user.click(screen.getAllByRole('button', { name: t('Action_Activate') })[0])

    await waitFor(() => {
      expect(requestsTo(fetchMock, '/api/v1/ledger-categories/4/toggle-active').length).toBe(1)
    })
  })
})
