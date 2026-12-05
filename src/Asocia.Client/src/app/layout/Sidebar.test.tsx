import { describe, expect, it } from 'vitest'
import { screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { Route, Routes } from 'react-router'

import type { Role } from '@/api/me'
import { i18n } from '@/i18n'
import { Sidebar, readSidebarCollapsed } from '@/app/layout/Sidebar'
import { MobileBottomNav } from '@/app/layout/MobileNavigation'
import { renderWithProviders } from '@/test/render'
import {
  installFetch,
  inventedMe,
  jsonResponse,
  problemResponse,
  requestsTo,
} from '@/test/fetch'

type ApiOptions = {
  roles: Role[]
  /** Estado HTTP del siguiente cierre de sesión. */
  logoutStatus?: number
}

function mockApi({ roles, logoutStatus = 204 }: ApiOptions) {
  let logoutCalls = 0

  return installFetch(async (request) => {
    const path = new URL(request.url).pathname

    if (path === '/api/v1/me') {
      return jsonResponse({ ...inventedMe, roles })
    }
    if (path === '/api/v1/settings/public') {
      return jsonResponse({
        associationName: 'Club Inventado',
        shortName: null,
        defaultCulture: 'es',
        hasLogo: false,
      })
    }
    if (path === '/api/v1/auth/csrf') {
      return jsonResponse({ token: 'invented-csrf' })
    }
    if (path === '/api/v1/auth/logout') {
      logoutCalls += 1
      // El primer intento puede fallar; el reintento siempre funciona.
      return logoutCalls === 1 && logoutStatus !== 204
        ? problemResponse(logoutStatus, 'internal.error')
        : new Response(null, { status: 204 })
    }

    return problemResponse(404, 'not_found')
  })
}

async function renderSidebar(roles: Role[], route = '/') {
  mockApi({ roles })
  await renderWithProviders(
    <Routes>
      <Route path="/login" element={<div>login-page</div>} />
      <Route path="*" element={<Sidebar />} />
    </Routes>,
    { route },
  )
  const nav = screen.getByTestId('sidebar-nav')
  // `me` llega por la API: se espera a que el menú esté completo.
  await within(nav).findByRole('link', { name: 'Inicio' })
  return nav
}

async function renderBottomNav(roles: Role[], route = '/') {
  mockApi({ roles })
  await renderWithProviders(
    <Routes>
      <Route path="*" element={<MobileBottomNav onMore={() => {}} />} />
    </Routes>,
    { route },
  )
  const nav = screen.getByTestId('bottom-nav')
  await within(nav).findByRole('link', { name: 'Inicio' })
  return nav
}

describe('columna lateral', () => {
  it('el socio sin cargo ve Inicio y Mi área, sin grupos de gestión', async () => {
    const nav = await renderSidebar([])
    const menu = within(nav)

    expect(menu.getByText('Mi área')).toBeInTheDocument()
    expect(menu.getByRole('link', { name: 'Inicio' })).toBeInTheDocument()
    expect(menu.getByRole('link', { name: 'Mis cuotas' })).toBeInTheDocument()
    expect(menu.getByRole('link', { name: 'Mis datos' })).toBeInTheDocument()
    expect(menu.queryByText('Socios')).not.toBeInTheDocument()
    expect(menu.queryByText('Tesorería')).not.toBeInTheDocument()
    expect(menu.queryByText('Configuración')).not.toBeInTheDocument()
  })

  it('el Tesorero ve Socios y Tesorería con sus subpáginas', async () => {
    const nav = await renderSidebar(['Treasurer'])

    expect(within(nav).getByText('Socios')).toBeInTheDocument()
    expect(within(nav).getByText('Tesorería')).toBeInTheDocument()
    expect(within(nav).getByRole('link', { name: 'Registro de socios' })).toBeInTheDocument()

    // Cada sección de Tesorería se puede desplegar con su flecha.
    for (const section of ['Cuotas', 'Banco', 'Caja']) {
      await userEvent.click(
        within(nav).getByRole('button', { name: `Mostrar u ocultar ${section}` }),
      )
    }

    for (const subPage of [
      'Cargos',
      'Tipos de cuota',
      'Importar extracto',
      'Historial de importaciones',
      'Revisar ingresos',
      'Cuentas',
      'Movimientos clasificados',
      'Clasificar movimientos',
      'Caja',
      'Justificantes',
      'Reglas',
      'Categorías',
      'Cuentas',
      'Estado de cuentas',
    ]) {
      expect(within(nav).getAllByRole('link', { name: subPage }).length).toBeGreaterThan(0)
    }

    expect(within(nav).queryByText('Configuración')).not.toBeInTheDocument()
  })

  it('el Secretario ve las subpáginas de consulta pero no las de operar', async () => {
    const nav = await renderSidebar(['Secretary'])

    await userEvent.click(
      within(nav).getByRole('button', { name: 'Mostrar u ocultar Banco' }),
    )

    expect(within(nav).getByRole('link', { name: 'Historial de importaciones' })).toBeInTheDocument()
    expect(within(nav).getByRole('link', { name: 'Cuentas' })).toBeInTheDocument()
    expect(within(nav).queryByRole('link', { name: 'Importar extracto' })).not.toBeInTheDocument()
    // Revisar ingresos se consulta, no se opera (tarea 253, punto 6).
    expect(within(nav).getByRole('link', { name: 'Revisar ingresos' })).toBeInTheDocument()
  })

  it('el Presidente ve Configuración sin Emails', async () => {
    const nav = await renderSidebar(['President'])

    expect(within(nav).getByText('Configuración')).toBeInTheDocument()
    expect(within(nav).queryByRole('link', { name: 'Emails' })).not.toBeInTheDocument()
  })

  it('el Admin ve Emails dentro de Ajustes', async () => {
    const nav = await renderSidebar(['Admin'])

    await userEvent.click(
      within(nav).getByRole('button', { name: 'Mostrar u ocultar Ajustes' }),
    )
    expect(within(nav).getByRole('link', { name: 'Emails' })).toBeInTheDocument()
  })

  it('marca la sección y la subpágina de la ruta actual', async () => {
    const nav = await renderSidebar(['Treasurer'], '/ledger/classify')

    const current = within(nav).getByRole('link', { name: 'Clasificar movimientos' })
    expect(current).toHaveAttribute('aria-current', 'page')
    expect(within(nav).getAllByRole('link', { name: 'Caja' }).length).toBeGreaterThan(0)
  })

  it('recuerda el plegado en localStorage y lo recupera al volver', async () => {
    mockApi({ roles: ['Treasurer'] })
    const { unmount } = await renderWithProviders(
      <Routes>
        <Route path="*" element={<Sidebar />} />
      </Routes>,
    )

    await userEvent.click(screen.getByRole('button', { name: 'Plegar menú' }))

    expect(readSidebarCollapsed()).toBe(true)
    expect(window.localStorage.getItem('asocia.sidebar.collapsed')).toBe('true')
    expect(screen.queryByText('Mis cuotas')).not.toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Desplegar menú' })).toBeInTheDocument()

    unmount()

    await renderWithProviders(
      <Routes>
        <Route path="*" element={<Sidebar />} />
      </Routes>,
    )

    expect(screen.getByRole('button', { name: 'Desplegar menú' })).toBeInTheDocument()
  })

  it('el menú del usuario cambia el idioma y cierra la sesión', async () => {
    const fetchMock = mockApi({ roles: [], logoutStatus: 500 })
    await renderWithProviders(
      <Routes>
        <Route path="/login" element={<div>login-page</div>} />
        <Route path="*" element={<Sidebar />} />
      </Routes>,
    )

    const user = userEvent.setup()
    await user.click(await screen.findByRole('button', { name: 'Marta Puig' }))
    await user.click(screen.getByRole('menuitemradio', { name: 'Catalán' }))

    expect(i18n.t('Nav_Home')).toBe('Inici')
    expect(window.localStorage.getItem('asocia.language')).toBe('ca')

    await user.click(screen.getByRole('button', { name: 'Marta Puig' }))
    await user.click(screen.getByRole('menuitem', { name: i18n.t('Logout_Submit', { ns: 'auth' }) }))

    expect(await screen.findByText(i18n.t('Logout_Error', { ns: 'auth' }))).toBeInTheDocument()
    expect(screen.queryByText('login-page')).not.toBeInTheDocument()
    expect(requestsTo(fetchMock, '/api/v1/auth/logout')).toHaveLength(1)

    await user.click(screen.getByRole('button', { name: 'Marta Puig' }))
    await user.click(screen.getByRole('menuitem', { name: i18n.t('Logout_Submit', { ns: 'auth' }) }))

    expect(await screen.findByText('login-page')).toBeInTheDocument()
    expect(requestsTo(fetchMock, '/api/v1/auth/logout')).toHaveLength(2)
  })
})

describe('barra inferior del móvil', () => {
  it('el socio sin cargo tiene Inicio, Mis cuotas y Mis datos', async () => {
    const nav = await renderBottomNav([])
    const menu = within(nav)

    expect(menu.getByRole('link', { name: 'Inicio' })).toBeInTheDocument()
    expect(await menu.findByRole('link', { name: 'Mis cuotas' })).toBeInTheDocument()
    expect(menu.getByRole('link', { name: 'Mis datos' })).toBeInTheDocument()
    expect(menu.queryByRole('button', { name: 'Más' })).not.toBeInTheDocument()
  })

  it('el Tesorero tiene Cuotas, Banco, Caja y Más', async () => {
    const nav = await renderBottomNav(['Treasurer'])
    const menu = within(nav)

    expect(await menu.findByRole('link', { name: 'Cuotas' })).toBeInTheDocument()
    expect(menu.getByRole('link', { name: 'Banco' })).toBeInTheDocument()
    expect(menu.getByRole('link', { name: 'Caja' })).toBeInTheDocument()
    expect(menu.getByRole('button', { name: 'Más' })).toBeInTheDocument()
  })

  it('el Admin tiene Socios y Ajustes', async () => {
    const nav = await renderBottomNav(['Admin'])
    const menu = within(nav)

    expect(await menu.findByRole('link', { name: 'Socios' })).toBeInTheDocument()
    expect(menu.getByRole('link', { name: 'Ajustes' })).toBeInTheDocument()
    expect(menu.getByRole('button', { name: 'Más' })).toBeInTheDocument()
  })
})
