const DESIGN_STORAGE_KEY = 'agent.openpencil.fig-instances.v1'

export interface StoredCanvasManifest {
  activeCanvasId?: string | null
  canvases?: Array<{ id: string; name: string; updatedAt?: number }>
}

export function readWebCanvasManifest(): StoredCanvasManifest | null {
  try {
    const raw = localStorage.getItem(DESIGN_STORAGE_KEY)
    if (!raw) return null
    return JSON.parse(raw) as StoredCanvasManifest
  } catch {
    return null
  }
}
