const STORAGE_KEY = 'agent.openpencil.fig-instances.v1'

export interface PersistedCanvasRecord {
  id: string
  name: string
  isPinned?: boolean
  /** 通过 @open-pencil/core 的 exportFigFile 编码的 .fig 二进制（base64） */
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

export function savePersistedCanvases(state: PersistedDesignState): void {
  try {
    localStorage.setItem(STORAGE_KEY, JSON.stringify(state))
  } catch {
    // 配额受限或隐私模式下静默忽略
  }
}
