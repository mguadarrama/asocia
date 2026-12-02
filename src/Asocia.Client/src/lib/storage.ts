const RETURN_TO_STORAGE_KEY = 'asocia.returnTo'

/** Ruta interna a la que volver después de entrar; se valida antes de usarla. */
export function safeReturnTo(value: string | null | undefined): string | null {
  if (!value) {
    return null
  }

  if (!value.startsWith('/') || value.startsWith('//') || value.includes('\\')) {
    return null
  }

  return value
}

export function readReturnTo(): string | null {
  try {
    return safeReturnTo(window.localStorage.getItem(RETURN_TO_STORAGE_KEY))
  } catch {
    return null
  }
}

export function storeReturnTo(value: string | null): void {
  try {
    if (value) {
      window.localStorage.setItem(RETURN_TO_STORAGE_KEY, value)
    } else {
      window.localStorage.removeItem(RETURN_TO_STORAGE_KEY)
    }
  } catch {
    // Sin localStorage: se usa la ruta de la URL o Inicio.
  }
}
