import { describe, expect, it } from 'vitest'
import { screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'

import { i18n } from '@/i18n'
import { formatDate, formatMoney } from '@/features/fees/format'
import { MyDataPage } from '@/features/me/MyDataPage'
import type { MyProfile } from '@/features/me/api'
import { renderWithProviders } from '@/test/render'
import { installFetch, inventedMe, jsonResponse, problemResponse, requestsTo } from '@/test/fetch'

/** Intl mete un espacio duro antes del euro: Testing Library normaliza. */
function normalizeMoney(value: string): string {
  return value.replace(/\u00a0/g, ' ')
}

const profile: MyProfile = {
  associationContactEmail: 'contacto@example.org',
  member: {
    id: 1,
    memberNumber: 42,
    firstName: 'Marta',
    lastName: 'Puig',
    alias: 'Marta P.',
    email: 'marta@example.org',
    phone: '600111222',
    nationalId: '00000000T',
    coHolderName: 'Pau Rius',
    notes: null,
    preferredCulture: 'es',
    joinedOn: '2026-01-15',
    leftOn: null,
    leaveReason: null,
    roles: ['Secretary'],
    lastLoginAtUtc: '2026-12-01T10:30:00Z',
    isSystemAccount: false,
    recurringFeeTypeName: 'Cuota mensual inventada',
    recurringFeeAmount: 15,
    capital: null,
  },
}

function mockProfile(firstAnswer: 'ok' | 'error' = 'ok', data: MyProfile = profile) {
  let calls = 0
  return installFetch(async (request) => {
    const path = new URL(request.url).pathname

    if (path === '/api/v1/me') {
      return jsonResponse(inventedMe)
    }

    if (path === '/api/v1/me/profile') {
      calls += 1
      if (firstAnswer === 'error' && calls === 1) {
        return problemResponse(500, 'internal.error')
      }
      return jsonResponse(data)
    }

    return problemResponse(404, 'not_found')
  })
}

describe('MyDataPage', () => {
  it('pinta los datos del socio y el enlace de descarga', async () => {
    mockProfile()

    await renderWithProviders(<MyDataPage />)

    expect(await screen.findByText('Marta Puig')).toBeInTheDocument()
    expect(screen.getByText('42')).toBeInTheDocument()
    expect(screen.getByText('Marta P.')).toBeInTheDocument()
    expect(screen.getByText('marta@example.org')).toBeInTheDocument()
    expect(screen.getByText('600111222')).toBeInTheDocument()
    expect(screen.getByText('00000000T')).toBeInTheDocument()
    expect(screen.getByText('Pau Rius')).toBeInTheDocument()
    expect(screen.getByText(formatDate('2026-01-15', 'es'))).toBeInTheDocument()
    expect(screen.getByText('Secretario')).toBeInTheDocument()

    // Nota de corrección con el email de contacto y enlace al aviso.
    expect(screen.getByText(/Para corregir tus datos/)).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'contacto@example.org' })).toHaveAttribute(
      'href',
      'mailto:contacto@example.org',
    )
    expect(
      screen.getByRole('link', {
        name: i18n.t('MyData_PrivacyLink', { ns: 'mydata' }),
      }),
    ).toHaveAttribute('href', '/Privacy')

    // El servidor manda Content-Disposition: attachment.
    const download = screen.getByRole('link', {
      name: i18n.t('MyData_Download', { ns: 'mydata' }),
    })
    expect(download).toHaveAttribute('href', '/api/v1/me/export')
    expect(download).toHaveAttribute('download')
  })

  it('una cuenta técnica sale sin número de socio y con su distintivo', async () => {
    mockProfile('ok', {
      ...profile,
      member: {
        ...profile.member,
        memberNumber: null,
        isSystemAccount: true,
        roles: ['Admin'],
      },
    })

    await renderWithProviders(<MyDataPage />)

    expect(
      await screen.findByText(i18n.t('MyData_SystemAccount', { ns: 'mydata' })),
    ).toBeInTheDocument()
    expect(
      screen.queryByText(i18n.t('MyData_Field_MemberNumber', { ns: 'mydata' })),
    ).not.toBeInTheDocument()
    expect(
      screen.queryByText(i18n.t('MyData_Field_JoinedOn', { ns: 'mydata' })),
    ).not.toBeInTheDocument()
    expect(screen.getByText('Administrador')).toBeInTheDocument()
  })

  it('traduce el error de la API y vuelve a pedir los datos al reintentar', async () => {
    const fetchMock = mockProfile('error')
    const user = userEvent.setup()

    await renderWithProviders(<MyDataPage />)

    expect(
      await screen.findByText(i18n.t('errors.internal.error', { ns: 'common' })),
    ).toBeInTheDocument()

    await user.click(
      screen.getByRole('button', { name: i18n.t('Common_Retry', { ns: 'common' }) }),
    )

    expect(await screen.findByText('Marta Puig')).toBeInTheDocument()
    expect(requestsTo(fetchMock, '/api/v1/me/profile')).toHaveLength(2)
  })

  it('enseña el capital social propio en una cooperativa', async () => {
    mockProfile('ok', {
      ...profile,
      member: {
        ...profile.member,
        capital: {
          balance: 350,
          entries: [
            { entryDate: '2026-02-01', amount: 400, concept: 'Aportación inicial' },
            { entryDate: '2026-03-01', amount: -50, concept: null },
          ],
        },
      },
    })

    await renderWithProviders(<MyDataPage />)

    expect(
      await screen.findByText(i18n.t('MyData_CapitalTitle', { ns: 'mydata' })),
    ).toBeInTheDocument()
    expect(
      screen.getByText(
        normalizeMoney(
          i18n.t('MyData_CapitalBalance', {
            ns: 'mydata',
            p0: formatMoney(350, 'es'),
          }),
        ),
      ),
    ).toBeInTheDocument()
    expect(screen.getByText(/Aportación inicial/)).toBeInTheDocument()
  })

  it('no enseña el capital en una asociación', async () => {
    mockProfile()

    await renderWithProviders(<MyDataPage />)

    await screen.findByText('Marta Puig')
    expect(
      screen.queryByText(i18n.t('MyData_CapitalTitle', { ns: 'mydata' })),
    ).not.toBeInTheDocument()
  })
})
