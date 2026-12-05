import { describe, expect, it } from 'vitest'
import { fireEvent, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'

import { i18n } from '@/i18n'
import { ExportPage } from '@/features/ledger/ExportPage'
import { todayISO } from '@/features/ledger/format'
import { renderWithProviders } from '@/test/render'

function t(key: string, options?: Record<string, unknown>) {
  return i18n.t(key, { ns: 'ledger', ...options })
}

function isoDate(year: number, month: number, day: number): string {
  return `${year}-${String(month).padStart(2, '0')}-${String(day).padStart(2, '0')}`
}

/** Último trimestre natural cerrado, calculado aparte de la pantalla. */
function expectedLastQuarter(): { from: string; to: string } {
  const now = new Date()
  const quarterStart = Math.floor(now.getMonth() / 3) * 3
  const start = new Date(now.getFullYear(), quarterStart - 3, 1)
  const end = new Date(now.getFullYear(), quarterStart, 0)
  return {
    from: isoDate(start.getFullYear(), start.getMonth() + 1, start.getDate()),
    to: isoDate(end.getFullYear(), end.getMonth() + 1, end.getDate()),
  }
}

describe('ExportPage', () => {
  it('pinta los dos ficheros y por defecto exporta este año en el idioma activo', async () => {
    await renderWithProviders(<ExportPage />, { route: '/ledger/export' })

    expect(
      screen.getByRole('heading', { level: 1, name: t('Export_Title') }),
    ).toBeInTheDocument()

    const year = new Date().getFullYear()
    expect(
      screen.getByRole('link', { name: t('Export_Movements_Download') }),
    ).toHaveAttribute(
      'href',
      `/api/v1/ledger/export?from=${year}-01-01&to=${todayISO()}&culture=es`,
    )
    expect(screen.getByRole('link', { name: t('Export_Summary_Download') })).toHaveAttribute(
      'href',
      `/api/v1/ledger/export/summary?from=${year}-01-01&to=${todayISO()}&culture=es`,
    )
  })

  it('los atajos cambian el rango de las dos descargas', async () => {
    const user = userEvent.setup()
    await renderWithProviders(<ExportPage />, { route: '/ledger/export' })

    await user.click(screen.getByRole('button', { name: t('Export_Range_PreviousYear') }))

    const year = new Date().getFullYear() - 1
    expect(
      screen.getByRole('link', { name: t('Export_Movements_Download') }),
    ).toHaveAttribute(
      'href',
      `/api/v1/ledger/export?from=${year}-01-01&to=${year}-12-31&culture=es`,
    )

    const quarter = expectedLastQuarter()
    await user.click(screen.getByRole('button', { name: t('Export_Range_LastQuarter') }))
    expect(
      screen.getByRole('link', { name: t('Export_Summary_Download') }),
    ).toHaveAttribute(
      'href',
      `/api/v1/ledger/export/summary?from=${quarter.from}&to=${quarter.to}&culture=es`,
    )
  })

  it('con la fecha final antes de la inicial no deja descargar', async () => {
    await renderWithProviders(<ExportPage />, { route: '/ledger/export' })

    fireEvent.change(screen.getByLabelText(t('Export_Filter_From')), {
      target: { value: '2027-03-01' },
    })
    fireEvent.change(screen.getByLabelText(t('Export_Filter_To')), {
      target: { value: '2027-02-01' },
    })

    expect(screen.getByRole('alert')).toHaveTextContent(t('Export_Error_Range'))
    expect(
      screen.queryByRole('link', { name: t('Export_Movements_Download') }),
    ).not.toBeInTheDocument()
    expect(
      screen.getByRole('button', { name: t('Export_Movements_Download') }),
    ).toBeDisabled()
  })

  it('un periodo de más de dos años tampoco deja descargar', async () => {
    await renderWithProviders(<ExportPage />, { route: '/ledger/export' })

    fireEvent.change(screen.getByLabelText(t('Export_Filter_From')), {
      target: { value: '2025-01-01' },
    })
    fireEvent.change(screen.getByLabelText(t('Export_Filter_To')), {
      target: { value: '2027-01-02' },
    })

    expect(screen.getByRole('alert')).toHaveTextContent(t('Export_Error_TooLong'))
    expect(
      screen.getByRole('button', { name: t('Export_Summary_Download') }),
    ).toBeDisabled()
  })

  it('en catalán pide las cabeceras en catalán', async () => {
    await renderWithProviders(<ExportPage />, { route: '/ledger/export', language: 'ca' })

    expect(
      screen.getByRole('link', { name: i18n.t('Export_Movements_Download', { ns: 'ledger' }) }),
    ).toHaveAttribute(
      'href',
      `/api/v1/ledger/export?from=${new Date().getFullYear()}-01-01&to=${todayISO()}&culture=ca`,
    )
  })
})
