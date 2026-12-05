export interface DesignCanvasMetaRecord {
  id: string
  name: string
  isPinned?: boolean
  updatedAt: number
}

export interface DesignCanvasManifest {
  activeCanvasId: string | null
  canvases: DesignCanvasMetaRecord[]
}

/**
 * 桌面宿主（Electron / 未来的 Avalonia）提供的 OpenPencil 原生磁盘持久化桥。
 * 渲染进程只面对这份契约，不关心底层是 Node fs、.NET File.WriteAllBytes 还是 Web IndexedDB。
 */
export interface DesignStorageBridge {
  loadManifest(): Promise<DesignCanvasManifest | null>
  saveManifest(manifest: DesignCanvasManifest): Promise<void>
  readFig(canvasId: string): Promise<Uint8Array | null>
  writeFig(canvasId: string, bytes: Uint8Array): Promise<void>
  deleteFig(canvasId: string): Promise<void>
}
