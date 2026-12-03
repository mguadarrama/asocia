import { describe, expect, it } from 'vitest'
import { screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'

import { i18n } from '@/i18n'
import { ChargeGeneratePage } from '@/features/fees/admin/ChargeGeneratePage'
import { installFeesApi } from '@/features/fees/admin/testUtils'
import { formatDate } from '@/features/fees/format'
import { renderWithProviders } from '@/test/render'
import { jsonResponse, problemResponse } from '@/test/fetch'

const feeTypeOption = {
  id: 1,
  name: 'Cuota mensual',
  kind: 'Periodic' as const,
  period: 'Monthly' as const,
  defaultAmount: 15,
}

const range = { start: '2026-01-01', end: '2026-01-31' }

function baseForm(overrides: Record<string, unknown> = {}) {
  return {
    feeTypes: [feeTypeOption],
    selectedType: null,
    periodRanges: [],
    selectedRange: null,
    year: 2026,
    currentYear: 2026,
    hasPreview: false,
    toCreate: 0,
    alreadyExisted: 0,
    suggestedConcept: null,
    suggestedAmount: null,
    suggestedDueDate: null,
    ...overrides,
  }
}

function mockGenerate(answer: 'ok' | 'no-types' | 'error' = 'ok', next: 'ok' | 'no-types' = 'ok') {
  let calls = 0
  return installFeesApi(async (request) => {
    const url = new URL(request.url)

    if (url.pathname === '/api/v1/fee-charges/generate-form') {
      calls += 1
      const current = calls === 1 ? answer : next
      if (current === 'error') {
        return problemResponse(500, 'internal.error')
      }
      if (current === 'no-types') {
        return jsonResponse(baseForm({ feeTypes: [] }))
      }

      const feeTypeId = url.searchParams.get('feeTypeId')
      const periodStart = url.searchParams.get('periodStart')
      if (!feeTypeId) {
        return jsonResponse(baseForm())
      }
      if (!periodStart) {
        return jsonResponse(baseForm({ selectedType: feeTypeOption, periodRanges: [range] }))
      }
      return jsonResponse(
        baseForm({
          selectedType: feeTypeOption,
          periodRanges: [range],
          selectedRange: range,
          hasPreview: true,
          toCreate: 3,
          alreadyExisted: 1,
          suggestedConcept: 'Cuota mensual 01/2026–01/2026',
          suggestedAmount: 15,
          suggestedDueDate: '2026-01-31',
        }),
      )
    }

    if (url.pathname === '/api/v1/fee-charges/generate' && request.method === 'POST') {
      return jsonResponse({ created: 3, alreadyExisted: 1 })
    }

    return problemResponse(404, 'not_found')
  })
}

describe('ChargeGeneratePage', () => {
  it('elige el periodo, enseña la vista previa y genera las cuotas', async () => {
    const { requests } = mockGenerate()
    const user = userEvent.setup()

    await renderWithProviders(<ChargeGeneratePage />, { route: '/fees/charges/generate' })

    await user.selectOptions(
      await screen.findByLabelText(i18n.t('Field_FeeType', { ns: 'fees' })),
      '1',
    )
    await user.click(
      screen.getByRole('button', { name: i18n.t('Generate_ShowPeriods', { ns: 'fees' }) }),
    )

    const rangeLabel = `${formatDate(range.start, 'es')} – ${formatDate(range.end, 'es')}`
    await user.click(await screen.findByRole('button', { name: rangeLabel }))

    expect(
      await screen.findByText(
        i18n.t('Generate_Preview', { ns: 'fees', p0: 3, p1: 1 }),
      ),
    ).toBeInTheDocument()
    expect(screen.getByLabelText(i18n.t('Field_ChargeAmount', { ns: 'fees' }))).toHaveValue(
      '15,00',
    )

    await user.click(
      screen.getByRole('button', { name: i18n.t('Generate_Submit', { ns: 'fees' }) }),
    )

    expect(
      await screen.findByText(i18n.t('Generate_Done', { ns: 'fees', p0: 3, p1: 1 })),
    ).toBeInTheDocument()

    const posted = requests.find(
      (request) => request.path === '/api/v1/fee-charges/generate' && request.method === 'POST',
    )
    expect(posted?.body).toEqual({
      feeTypeId: 1,
      periodStart: '2026-01-01',
      amount: 15,
      dueDate: '2026-01-31',
      concept: 'Cuota mensual 01/2026–01/2026',
    })

    const rangeRequest = requests.find(
      (request) =>
        request.path === '/api/v1/fee-charges/generate-form' &&
        request.search.includes('periodStart=2026-01-01'),
    )
    expect(rangeRequest).toBeDefined()
  })

  it('avisa cuando no hay tipos periódicos activos', async () => {
    mockGenerate('no-types')

    await renderWithProviders(<ChargeGeneratePage />, { route: '/fees/charges/generate' })

    expect(
      await screen.findByText(i18n.t('Generate_NoTypes', { ns: 'fees' })),
    ).toBeInTheDocument()
  })

  it('traduce el error de la API y vuelve a pedir el formulario', async () => {
    mockGenerate('error', 'ok')
    const user = userEvent.setup()

    await renderWithProviders(<ChargeGeneratePage />, { route: '/fees/charges/generate' })

    expect(
      await screen.findByText(i18n.t('errors.internal.error', { ns: 'common' })),
    ).toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: i18n.t('Common_Retry', { ns: 'common' }) }))

    await waitFor(() =>
      expect(
        screen.getByLabelText(i18n.t('Field_FeeType', { ns: 'fees' })),
      ).toBeInTheDocument(),
    )
  })
})
