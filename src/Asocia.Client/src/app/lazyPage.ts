import { lazy, type ComponentType } from 'react'

/** Un módulo de pantalla: el componente puede convivir con otras utilidades. */
type PageModule = Record<string, unknown>

/**
 * Marca en `sessionStorage` que se ha pedido una recarga por un trozo que ya
 * no se podía descargar (por ejemplo, tras desplegar una versión nueva).
 * Sobrevive a la recarga y se borra cuando un trozo vuelve a cargar bien.
 */
const CHUNK_RELOAD_KEY = 'asocia.chunkReload'

type ChunkReloadStorage = Pick<Storage, 'getItem' | 'setItem' | 'removeItem'>

function chunkReloadStorage(): ChunkReloadStorage | null {
  try {
    return window.sessionStorage
  } catch {
    // Sin sessionStorage (modo privado, permisos): no se puede recordar.
    return null
  }
}

/**
 * Deja marcada la recarga y devuelve `true` solo la primera vez. Si el trozo
 * sigue sin descargarse después de recargar, devuelve `false` y la pantalla no
 * entra en un bucle de recargas.
 */
export function claimChunkReload(storage: ChunkReloadStorage): boolean {
  try {
    if (storage.getItem(CHUNK_RELOAD_KEY) === '1') {
      return false
    }
    storage.setItem(CHUNK_RELOAD_KEY, '1')
    return true
  } catch {
    return false
  }
}

/** El trozo ha vuelto a cargar: la próxima recarga puede volver a intentarse. */
export function clearChunkReload(storage: ChunkReloadStorage): void {
  try {
    storage.removeItem(CHUNK_RELOAD_KEY)
  } catch {
    // Sin almacenamiento: nada que limpiar.
  }
}

/** Efectos del navegador que la carga de un trozo necesita (los tests los cambian). */
type PageChunkDeps = {
  storage: ChunkReloadStorage | null
  reload: () => void
}

function pageChunkDeps(): PageChunkDeps {
  return {
    storage: chunkReloadStorage(),
    reload: () => window.location.reload(),
  }
}

/**
 * Descarga el módulo de una pantalla y devuelve el componente exportado. Si el
 * trozo falla porque acaba de desplegarse una versión nueva, recarga la página
 * una vez en lugar de dejarla en blanco.
 */
export async function loadPageChunk<M extends PageModule, K extends keyof M & string>(
  load: () => Promise<M>,
  name: K,
  deps: PageChunkDeps = pageChunkDeps(),
): Promise<{ default: ComponentType<any> }> {
  try {
    const module = await load()
    if (deps.storage) {
      clearChunkReload(deps.storage)
    }
    return { default: module[name] as ComponentType<any> }
  } catch (error) {
    if (deps.storage && claimChunkReload(deps.storage)) {
      deps.reload()
      // La página se está recargando: no hay nada que pintar.
      return new Promise<never>(() => {})
    }
    throw error
  }
}

/**
 * Carga perezosa de una pantalla con exportación con nombre. Cada pantalla va
 * en su propio trozo.
 */
export function lazyPage<M extends PageModule, K extends keyof M & string>(
  load: () => Promise<M>,
  name: K,
) {
  return lazy<ComponentType<any>>(() => loadPageChunk(load, name))
}
