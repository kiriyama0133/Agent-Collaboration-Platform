import { hasDesktopBridge, type DesignStorageBridge } from '@agent/platform'

const STORAGE_KEY = 'agent.openpencil.fig-instances.v1'
const IDB_NAME = 'agent-openpencil-storage'
const IDB_VERSION = 1
const IDB_STORE = 'canvas-figs'

function getDesktopDesignBridge(): DesignStorageBridge | undefined {
  if (!hasDesktopBridge()) return undefined
  return (window as { agentBridge?: { design?: DesignStorageBridge } }).agentBridge?.design
}

export interface PersistedCanvasRecord {
  id: string
  name: string
  isPinned?: boolean
  /** 兼容旧版 localStorage base64 字段；新数据全部写入 IndexedDB 避免 5MB 配额溢出 */
  figBase64?: string
  updatedAt: number
}

export interface PersistedDesignState {
  activeCanvasId: string | null
  canvases: PersistedCanvasRecord[]
}

export function bytesToBase64(bytes: Uint8Array): string {
  let binary = ''
  const chunk = 0x8000
  for (let i = 0; i < bytes.length; i += chunk) {
    const slice = bytes.subarray(i, i + chunk)
    binary += String.fromCharCode(...slice)
  }
  return btoa(binary)
}

export function base64ToArrayBuffer(base64: string): ArrayBuffer {
  const binary = atob(base64)
  const bytes = new Uint8Array(binary.length)
  for (let i = 0; i < binary.length; i += 1) {
    bytes[i] = binary.charCodeAt(i)
  }
  return bytes.buffer
}

function openFigDatabase(): Promise<IDBDatabase | null> {
  if (typeof indexedDB === 'undefined') return Promise.resolve(null)
  return new Promise((resolve) => {
    try {
      const request = indexedDB.open(IDB_NAME, IDB_VERSION)
      request.addEventListener('upgradeneeded', () => {
        const db = request.result
        if (!db.objectStoreNames.contains(IDB_STORE)) {
          db.createObjectStore(IDB_STORE)
        }
      })
      request.addEventListener('success', () => resolve(request.result))
      request.addEventListener('error', () => {
        console.error('[openpencil] IndexedDB open failed:', request.error)
        resolve(null)
      })
    } catch (error) {
      console.error('[openpencil] IndexedDB unavailable:', error)
      resolve(null)
    }
  })
}

export async function saveCanvasFigBytes(canvasId: string, bytes: Uint8Array): Promise<boolean> {
  const desktop = getDesktopDesignBridge()
  if (desktop) {
    try {
      await desktop.writeFig(canvasId, bytes)
      return true
    } catch (error) {
      console.error('[openpencil] Desktop writeFig failed:', error)
      return false
    }
  }

  const db = await openFigDatabase()
  if (!db) return false
  return new Promise((resolve) => {
    try {
      const tx = db.transaction(IDB_STORE, 'readwrite')
      const store = tx.objectStore(IDB_STORE)
      // 存独立拷贝，避免底层 ArrayBuffer 被外部复用或 detach
      const copy = new Uint8Array(bytes.byteLength)
      copy.set(bytes)
      store.put(copy, canvasId)
      tx.addEventListener('complete', () => {
        db.close()
        resolve(true)
      })
      tx.addEventListener('error', () => {
        console.error('[openpencil] IndexedDB save failed:', tx.error)
        db.close()
        resolve(false)
      })
    } catch (error) {
      console.error('[openpencil] IndexedDB save error:', error)
      db.close()
      resolve(false)
    }
  })
}

export async function loadCanvasFigBytes(canvasId: string): Promise<ArrayBuffer | null> {
  const desktop = getDesktopDesignBridge()
  if (desktop) {
    try {
      const bytes = await desktop.readFig(canvasId)
      if (!bytes || bytes.byteLength === 0) return null
      const copy = new Uint8Array(bytes.byteLength)
      copy.set(bytes)
      return copy.buffer
    } catch (error) {
      console.error('[openpencil] Desktop readFig failed:', error)
      return null
    }
  }

  const db = await openFigDatabase()
  if (!db) return null
  return new Promise((resolve) => {
    try {
      const tx = db.transaction(IDB_STORE, 'readonly')
      const store = tx.objectStore(IDB_STORE)
      const request = store.get(canvasId)
      request.addEventListener('success', () => {
        const value = request.result as Uint8Array | ArrayBuffer | undefined
        db.close()
        if (!value) {
          resolve(null)
          return
        }
        if (value instanceof ArrayBuffer) {
          resolve(value.slice(0))
          return
        }
        const copy = new Uint8Array(value.byteLength)
        copy.set(value)
        resolve(copy.buffer)
      })
      request.addEventListener('error', () => {
        console.error('[openpencil] IndexedDB load failed:', request.error)
        db.close()
        resolve(null)
      })
    } catch (error) {
      console.error('[openpencil] IndexedDB load error:', error)
      db.close()
      resolve(null)
    }
  })
}

export async function deleteCanvasFigBytes(canvasId: string): Promise<void> {
  const desktop = getDesktopDesignBridge()
  if (desktop) {
    await desktop.deleteFig(canvasId).catch((error) => {
      console.error('[openpencil] Desktop deleteFig failed:', error)
    })
    return
  }

  const db = await openFigDatabase()
  if (!db) return
  await new Promise<void>((resolve) => {
    try {
      const tx = db.transaction(IDB_STORE, 'readwrite')
      tx.objectStore(IDB_STORE).delete(canvasId)
      tx.addEventListener('complete', () => {
        db.close()
        resolve()
      })
      tx.addEventListener('error', () => {
        db.close()
        resolve()
      })
    } catch {
      db.close()
      resolve()
    }
  })
}

export function loadPersistedCanvases(): PersistedDesignState | null {
  try {
    const raw = localStorage.getItem(STORAGE_KEY)
    if (!raw) return null
    const parsed = JSON.parse(raw) as unknown
    if (
      parsed &&
      typeof parsed === 'object' &&
      Array.isArray((parsed as PersistedDesignState).canvases)
    ) {
      return parsed as PersistedDesignState
    }
  } catch {
    // 忽略损坏的本地缓存
  }
  return null
}

export async function loadPersistedCanvasesAsync(): Promise<PersistedDesignState | null> {
  const desktop = getDesktopDesignBridge()
  if (desktop) {
    try {
      const manifest = await desktop.loadManifest()
      if (manifest && Array.isArray(manifest.canvases)) {
        return manifest
      }
    } catch (error) {
      console.error('[openpencil] Desktop loadManifest failed:', error)
    }
  }
  return loadPersistedCanvases()
}

/** 仅在 localStorage 保存轻量元信息列表；桌面端同步写入原生磁盘 manifest.json */
export function savePersistedCanvases(state: PersistedDesignState): void {
  const lightweight: PersistedDesignState = {
    activeCanvasId: state.activeCanvasId,
    canvases: state.canvases.map(({ id, name, isPinned, updatedAt }) => ({
      id,
      name,
      isPinned,
      updatedAt,
    })),
  }

  const desktop = getDesktopDesignBridge()
  if (desktop) {
    void desktop.saveManifest(lightweight).catch((error) => {
      console.error('[openpencil] Desktop saveManifest failed:', error)
    })
  }

  try {
    localStorage.setItem(STORAGE_KEY, JSON.stringify(lightweight))
  } catch (error) {
    console.error('[openpencil] localStorage metadata save failed:', error)
  }
}
