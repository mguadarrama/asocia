import { describe, expect, it } from 'vitest'

import { readReturnTo, safeReturnTo, storeReturnTo } from '@/lib/storage'

describe('ruta de vuelta', () => {
  it('se queda solo con el pathname y descarta los parámetros y el hash', () => {
    expect(safeReturnTo('/members?search=Marta&status=active#lista')).toBe('/members')
    expect(safeReturnTo('/fees/charges?page=2')).toBe('/fees/charges')
    expect(safeReturnTo('/')).toBe('/')
  })

  it('rechaza rutas que no son internas', () => {
    expect(safeReturnTo('https://example.org/members')).toBeNull()
    expect(safeReturnTo('//example.org/members')).toBeNull()
    expect(safeReturnTo('/members\\..\\secret')).toBeNull()
    expect(safeReturnTo(null)).toBeNull()
  })

  it('vive en sessionStorage y se borra al leerla', () => {
    storeReturnTo('/members?search=Marta')

    expect(window.localStorage.length).toBe(0)
    expect(window.sessionStorage.length).toBe(1)

    expect(readReturnTo()).toBe('/members')
    expect(window.sessionStorage.length).toBe(0)
    expect(readReturnTo()).toBeNull()
  })
})
