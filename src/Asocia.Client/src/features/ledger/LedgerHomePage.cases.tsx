import { describe, expect, it } from 'vitest'
import { screen } from '@testing-library/react'

import { i18n } from '@/i18n'
import { LedgerHomePage } from '@/features/ledger/LedgerHomePage'
import { mockLedgerApi } from '@/features/ledger/testFixtures'
import { renderWithProviders } from '@/test/render'
import { problemResponse } from '@/test/fetch'

function t(key: string, options?: Record<string, unknown>) {
  return i18n.t(key, { ns: 'ledger', ...options })
}

function mockHome(roles: Parameters<typeof mockLedgerApi>[1]) {
  return mockLedgerApi(() => problemResponse(404, 'not_found'), roles)
}

describe('LedgerHomePage', () => {
  it('lleva a todas las secciones cuando hay rol de tesorería', async () => {
    mockHome(['Treasurer'])

    await renderWithProviders(<LedgerHomePage />, { route: '/ledger' })

    expect(await screen.findByRole('link', { name: t('Nav_Cash') })).toHaveAttribute(
      'href',
      '/ledger/cash',
    )
    expect(screen.getByRole('link', { name: t('Link_Classify') })).toBeInTheDocument()
    expect(screen.getByRole('link', { name: t('Link_Movements') })).toBeInTheDocument()
    expect(screen.getByRole('link', { name: t('Link_Categories') })).toBeInTheDocument()
    expect(screen.getByRole('link', { name: t('Link_Rules') })).toBeInTheDocument()
    expect(screen.getByRole('link', { name: t('Nav_CashAccounts') })).toBeInTheDocument()
    expect(screen.getByRole('link', { name: t('Link_Statement') })).toBeInTheDocument()
  })

  it('a la Junta que no lleva la tesorería solo le enseña el estado de cuentas', async () => {
    mockHome(['Secretary'])

    await renderWithProviders(<LedgerHomePage />, { route: '/ledger' })

    expect(await screen.findByRole('link', { name: t('Link_Statement') })).toBeInTheDocument()
    expect(screen.queryByRole('link', { name: t('Nav_Cash') })).not.toBeInTheDocument()
    expect(screen.queryByRole('link', { name: t('Link_Classify') })).not.toBeInTheDocument()
  })
})
