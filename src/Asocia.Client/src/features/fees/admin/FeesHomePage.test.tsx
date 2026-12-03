import { describe, expect, it } from 'vitest'
import { screen } from '@testing-library/react'

import { i18n } from '@/i18n'
import { FeesHomePage } from '@/features/fees/admin/FeesHomePage'
import { renderWithProviders } from '@/test/render'

describe('FeesHomePage', () => {
  it('enlaza con los tipos de cuota y con quién debe qué', async () => {
    await renderWithProviders(<FeesHomePage />, { route: '/fees' })

    expect(
      screen.getByRole('heading', { name: i18n.t('Fees_Title', { ns: 'fees' }) }),
    ).toBeInTheDocument()

    const types = screen.getAllByRole('link', {
      name: i18n.t('Action_Details', { ns: 'fees' }),
    })
    expect(types[0]).toHaveAttribute('href', '/fees/types')
    expect(types[1]).toHaveAttribute('href', '/fees/charges')

    expect(
      screen.getByRole('link', { name: i18n.t('Fees_Types_Link', { ns: 'fees' }) }),
    ).toHaveAttribute('href', '/fees/types')
    expect(
      screen.getByRole('link', { name: i18n.t('Fees_Debts_Link', { ns: 'fees' }) }),
    ).toHaveAttribute('href', '/fees/charges')
  })
})
