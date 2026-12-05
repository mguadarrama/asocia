import { describe, expect, it } from 'vitest'

import type { Role } from '@/api/me'
import {
  mobileNavigation,
  navigationBreadcrumbKeys,
  visibleNavigationGroups,
  visibleSubItems,
} from '@/app/navigation'

function visibleKeys(roles: Role[]): string[] {
  return visibleNavigationGroups(true, roles).flatMap((group) => [
    ...(group.labelKey ? [group.labelKey] : []),
    ...group.items.flatMap((item) => [
      item.labelKey,
      ...visibleSubItems(item, true, roles).map((subItem) => subItem.labelKey),
    ]),
  ])
}

describe('columna lateral por rol', () => {
  it('el socio sin cargo ve Inicio y Mi área, sin secciones de gestión', () => {
    const groups = visibleNavigationGroups(true, [])

    expect(groups.map((group) => group.key)).toEqual(['home', 'myArea'])
    expect(visibleKeys([])).toEqual([
      'Nav_Home',
      'common:Nav_Group_MyArea',
      'fees:Nav_MyFees',
      'Nav_MyData',
    ])
  })

  it('el Tesorero ve Socios, Tesorería y todas sus subpáginas', () => {
    const groups = visibleNavigationGroups(true, ['Treasurer'])

    expect(groups.map((group) => group.key)).toEqual(['home', 'myArea', 'members', 'treasury'])
    expect(visibleKeys(['Treasurer'])).toEqual([
      'Nav_Home',
      'common:Nav_Group_MyArea',
      'fees:Nav_MyFees',
      'Nav_MyData',
      'members:Nav_Members',
      'members:Nav_Register',
      'common:Nav_Group_Treasury',
      'fees:Nav_Fees',
      'common:Nav_Sub_FeeCharges',
      'fees:Types_Title',
      'banking:Nav_Banking',
      'banking:Link_Import',
      'banking:Link_Imports',
      'banking:Reconcile_Title',
      'banking:Link_Accounts',
      'ledger:Nav_Cash',
      'ledger:Link_Movements',
      'ledger:Link_Classify',
      'ledger:Nav_Cash',
      'ledger:Link_Documents',
      'ledger:Link_Rules',
      'ledger:Link_Categories',
      'common:Nav_Sub_LedgerAccounts',
      'ledger:Link_Statement',
      'ledger:Link_Export',
    ])
  })

  it('el Secretario ve los grupos del Tesorero pero no las subpáginas de operar', () => {
    const groups = visibleNavigationGroups(true, ['Secretary'])

    expect(groups.map((group) => group.key)).toEqual(['home', 'myArea', 'members', 'treasury'])
    const keys = visibleKeys(['Secretary'])
    expect(keys).toContain('banking:Link_Imports')
    expect(keys).not.toContain('banking:Link_Import')
    // Revisar ingresos se consulta, pero no se opera (tarea 253, punto 6).
    expect(keys).toContain('banking:Reconcile_Title')
  })

  it('el Presidente ve además Configuración, sin la pantalla de Emails', () => {
    const groups = visibleNavigationGroups(true, ['President'])

    expect(groups.map((group) => group.key)).toEqual([
      'home',
      'myArea',
      'members',
      'treasury',
      'settings',
    ])
    const settings = groups.find((group) => group.key === 'settings')
    expect(settings?.items[0].subItems?.map((subItem) => subItem.labelKey)).toEqual([
      'common:Nav_Section_Association',
      'settings:Nav_PublicHome',
      'settings:Nav_Roles',
      'settings:Nav_Privacy',
      'settings:Nav_Audit',
    ])
  })

  it('el Admin ve Emails dentro de Configuración', () => {
    const groups = visibleNavigationGroups(true, ['Admin'])
    const settings = groups.find((group) => group.key === 'settings')

    expect(settings?.items[0].subItems?.map((subItem) => subItem.labelKey)).toContain(
      'email:Menu_Emails',
    )
  })

  it('sin sesión no hay ninguna entrada', () => {
    expect(visibleNavigationGroups(false, [])).toHaveLength(0)
  })
})

describe('barra inferior del móvil', () => {
  it('el socio sin cargo tiene Inicio, Mis cuotas y Mis datos', () => {
    expect(mobileNavigation([]).map((entry) => entry.labelKey)).toEqual([
      'Nav_Home',
      'fees:Nav_MyFees',
      'Nav_MyData',
    ])
  })

  it('el Tesorero tiene Inicio, Cuotas, Banco, Caja y Más', () => {
    expect(mobileNavigation(['Treasurer']).map((entry) => entry.labelKey)).toEqual([
      'Nav_Home',
      'fees:Nav_Fees',
      'banking:Nav_Banking',
      'ledger:Nav_Cash',
      'Nav_More',
    ])
  })

  it('el Secretario y el Presidente tienen Inicio, Socios, Cuotas y Más', () => {
    const expected = ['Nav_Home', 'members:Nav_Members', 'fees:Nav_Fees', 'Nav_More']

    expect(mobileNavigation(['Secretary']).map((entry) => entry.labelKey)).toEqual(expected)
    expect(mobileNavigation(['President']).map((entry) => entry.labelKey)).toEqual(expected)
  })

  it('el Admin tiene Inicio, Socios, Ajustes y Más', () => {
    expect(mobileNavigation(['Admin']).map((entry) => entry.labelKey)).toEqual([
      'Nav_Home',
      'members:Nav_Members',
      'settings:Nav_Settings',
      'Nav_More',
    ])
  })

  it('si hay varios roles gana la primera regla: Admin, Tesorería, Junta', () => {
    expect(mobileNavigation(['Treasurer', 'Admin']).map((entry) => entry.labelKey)).toEqual([
      'Nav_Home',
      'members:Nav_Members',
      'settings:Nav_Settings',
      'Nav_More',
    ])
    expect(mobileNavigation(['Treasurer', 'Secretary'])[4].labelKey).toBe('Nav_More')
  })
})

describe('migas de pan', () => {
  it('enseñan grupo, sección y subpágina', () => {
    expect(navigationBreadcrumbKeys('/ledger/classify')).toEqual([
      'common:Nav_Group_Treasury',
      'ledger:Nav_Cash',
      'ledger:Link_Classify',
    ])
  })

  it('enseñan el grupo y el registro de socios', () => {
    expect(navigationBreadcrumbKeys('/members')).toEqual([
      'members:Nav_Members',
      'members:Nav_Register',
    ])
  })

  it('una ficha de socio se queda en el registro', () => {
    expect(navigationBreadcrumbKeys('/members/7')).toEqual([
      'members:Nav_Members',
      'members:Nav_Register',
    ])
  })

  it('sin coincidencia no hay migas', () => {
    expect(navigationBreadcrumbKeys('/forbidden')).toEqual([])
  })
})
