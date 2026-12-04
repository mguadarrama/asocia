import { describe, expect, it, vi } from 'vitest'
import { screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'

import { i18n } from '@/i18n'
import { Header } from '@/app/layout/Header'
import { renderWithProviders } from '@/test/render'

describe('Header del móvil', () => {
  it('enseña el título de la página y las iniciales, y abre el panel', async () => {
    const onOpenMenu = vi.fn()
    const user = userEvent.setup()

    await renderWithProviders(
      <Header title="Caja" displayName="Marta Puig" onOpenMenu={onOpenMenu} />,
    )

    expect(screen.getByText('Caja')).toBeInTheDocument()
    expect(screen.getByText('MP')).toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: i18n.t('Nav_Menu') }))
    await user.click(screen.getByRole('button', { name: 'Marta Puig' }))

    expect(onOpenMenu).toHaveBeenCalledTimes(2)
  })
})
