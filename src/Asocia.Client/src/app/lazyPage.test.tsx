import { Suspense, type ReactNode } from 'react'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { render, screen, waitFor } from '@testing-library/react'

import { claimChunkReload, clearChunkReload, lazyPage, loadPageChunk } from './lazyPage'

function memoryStorage() {
  const values = new Map<string, string>()

  return {
    getItem: (key: string) => values.get(key) ?? null,
    setItem: (key: string, value: string) => {
      values.set(key, value)
    },
    removeItem: (key: string) => {
      values.delete(key)
    },
    has: (key: string) => values.has(key),
  }
}

function InventedPage() {
  return <p>Pantalla inventada</p>
}

describe('recarga por un trozo caducado', () => {
  it('solo deja marcada la primera recarga hasta que un trozo carga bien', () => {
    const storage = memoryStorage()

    expect(claimChunkReload(storage)).toBe(true)
    expect(claimChunkReload(storage)).toBe(false)

    clearChunkReload(storage)
    expect(storage.has('asocia.chunkReload')).toBe(false)
    expect(claimChunkReload(storage)).toBe(true)
  })

  it('si el almacenamiento falla, no se recarga en bucle', () => {
    const brokenStorage = {
      getItem: () => {
        throw new Error('storage_disabled')
      },
      setItem: () => {
        throw new Error('storage_disabled')
      },
      removeItem: () => {
        throw new Error('storage_disabled')
      },
    }

    expect(claimChunkReload(brokenStorage)).toBe(false)
    expect(() => clearChunkReload(brokenStorage)).not.toThrow()
  })
})

describe('loadPageChunk', () => {
  it('borra la marca de recarga cuando el trozo carga bien', async () => {
    const storage = memoryStorage()
    storage.setItem('asocia.chunkReload', '1')

    const module = await loadPageChunk(async () => ({ InventedPage }), 'InventedPage', {
      storage,
      reload: vi.fn(),
    })

    expect(module.default).toBe(InventedPage)
    expect(storage.has('asocia.chunkReload')).toBe(false)
  })

  it('recarga una vez cuando el trozo no se descarga y no lo reintenta', async () => {
    const storage = memoryStorage()
    const reload = vi.fn()
    const loadMissing = async (): Promise<{ InventedPage: () => ReactNode }> => {
      throw new Error('chunk_missing')
    }

    // La pantalla se queda esperando: la recarga es la que resuelve el problema.
    void loadPageChunk(loadMissing, 'InventedPage', { storage, reload })

    await waitFor(() => expect(reload).toHaveBeenCalledTimes(1))
    expect(storage.has('asocia.chunkReload')).toBe(true)

    // Si el trozo sigue sin descargarse después de recargar, no se recarga otra vez.
    await expect(
      loadPageChunk(loadMissing, 'InventedPage', { storage, reload }),
    ).rejects.toThrow('chunk_missing')
    expect(reload).toHaveBeenCalledTimes(1)
  })
})

describe('lazyPage', () => {
  beforeEach(() => {
    window.sessionStorage.clear()
  })

  it('monta la pantalla del trozo cuando termina de descargar', async () => {
    const Page = lazyPage(async () => ({ InventedPage }), 'InventedPage')

    render(
      <Suspense fallback={<p>Esperando</p>}>
        <Page />
      </Suspense>,
    )

    expect(await screen.findByText('Pantalla inventada')).toBeInTheDocument()
  })
})
