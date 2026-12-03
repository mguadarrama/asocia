const RETURN_TO_STORAGE_KEY = 'asocia.returnTo'

/**
 * Ruta interna a la que volver después de entrar; se valida antes de usarla.
 * Solo se conserva el pathname: la query string puede llevar búsquedas con
 * datos personales y no tiene por qué quedarse en el navegador.
 */
export function safeReturnTo(value: string | null | undefined): string | null {
  if (!value) {
    return null
  }

  if (!value.startsWith('/') || value.startsWith('//') || value.includes('\\')) {
    return null
  }

  try {
    return new URL(value, 'http://localhost').pathname
  } catch {
    return null
  }
}

/** Lee la ruta de vuelta y la borra: solo vale para el intento en curso. */
export function readReturnTo(): string | null {
  try {
    const stored = window.sessionStorage.getItem(RETURN_TO_STORAGE_KEY)
    window.sessionStorage.removeItem(RETURN_TO_STORAGE_KEY)
    return safeReturnTo(stored)
  } catch {
    return null
  }
}

export function storeReturnTo(value: string | null): void {
  try {
    const safe = safeReturnTo(value)
    if (safe) {
      window.sessionStorage.setItem(RETURN_TO_STORAGE_KEY, safe)
    } else {
      window.sessionStorage.removeItem(RETURN_TO_STORAGE_KEY)
    }
  } catch {
    // Sin sessionStorage: se usa la ruta de la URL o Inicio.
  }
}
