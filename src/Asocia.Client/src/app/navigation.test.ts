import { describe, expect, it } from 'vitest'

import type { Role } from '@/api/me'
import {
  primaryNavigationItems,
  visibleNavigationGroups,
  visibleNavigationItems,
} from '@/app/navigation'

function visibleKeys(roles: Role[]): string[] {
  const primary = visibleNavigationItems(primaryNavigationItems, true, roles)
  const groups = visibleNavigationGroups(true, roles)

  return [
    ...primary.map((item) => item.labelKey),
    ...groups.flatMap((group) => group.items.map((item) => item.labelKey)),
  ]
}

describe('menú por rol', () => {
  it('el socio solo ve Inicio, Mis cuotas y Mis datos', () => {
    expect(visibleKeys([])).toEqual(['Nav_Home', 'fees:Nav_MyFees', 'Nav_MyData'])
  })

  it('el Tesorero ve Socios y Tesorería, pero no Configuración', () => {
    expect(visibleKeys(['Treasurer'])).toEqual([
      'Nav_Home',
      'fees:Nav_MyFees',
      'Nav_MyData',
      'members:Nav_Members',
      'fees:Nav_Fees',
      'banking:Nav_Banking',
      'ledger:Nav_Ledger',
    ])
  })

  it('el Secretario ve lo mismo que el Tesorero y tampoco Configuración', () => {
    expect(visibleKeys(['Secretary'])).toEqual(visibleKeys(['Treasurer']))
  })

  it('el Presidente ve además Configuración', () => {
    expect(visibleKeys(['President'])).toEqual([
      ...visibleKeys(['Treasurer']),
      'settings:Nav_Settings',
    ])
  })

  it('el Admin ve todo', () => {
    expect(visibleKeys(['Admin'])).toEqual(visibleKeys(['President']))
  })

  it('los grupos de Tesorería y Configuración se agrupan con su título', () => {
    const groups = visibleNavigationGroups(true, ['President'])

    expect(groups.map((group) => group.key)).toEqual(['members', 'treasury', 'settings'])
    expect(groups[1].items.map((item) => item.labelKey)).toEqual([
      'fees:Nav_Fees',
      'banking:Nav_Banking',
      'ledger:Nav_Ledger',
    ])
  })

  it('sin sesión no se enseña ninguna entrada', () => {
    expect(visibleNavigationItems(primaryNavigationItems, false, [])).toHaveLength(0)
    expect(visibleNavigationGroups(false, [])).toHaveLength(0)
  })
})
