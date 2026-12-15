import type { ChatAttachmentDto } from '@kiriyama-agent/remote-sdk'
import { hasDesktopBridge, type DesignStorageBridge } from '@agent/platform'
import { readWebCanvasManifest } from '../composables/useCanvasMentions'

const OPENPENCIL_BRIDGE_KEY = Symbol.for('@agent/openpencil/bridge')

export interface CanvasReference {
  id: string
  name: string
}

export interface CanvasMentionItem extends CanvasReference {
  active: boolean
  nodeCount?: number
  updatedAt?: number
}

interface LiveOpenPencilBridge {
  listCanvases(): Array<{
    id: string
    name: string
    nodeCount: number
    updatedAt: number
    active: boolean
  }>
  exportPng?(canvasId?: string, nodeId?: string, scale?: number): Promise<string>
}

function getLiveBridge(): LiveOpenPencilBridge | undefined {
  return (globalThis as Record<PropertyKey, unknown>)[OPENPENCIL_BRIDGE_KEY] as
    | LiveOpenPencilBridge
    | undefined
}

/**
 * 列出当前所有可引用的 OpenPencil 画布实例：
 * 1. 若 OpenPencil 微应用已挂载，直接读活桥（含实时图层数与激活状态）；
 * 2. 否则依次回退读取桌面端原生磁盘 manifest 或 Web localStorage 清单，实现零耦合跨应用协作。
 */
export async function listReferenceableCanvases(): Promise<CanvasMentionItem[]> {
  const bridge = getLiveBridge()
  if (bridge) {
    return bridge.listCanvases().map((item) => ({
      id: item.id,
      name: item.name,
      active: item.active,
      nodeCount: item.nodeCount,
      updatedAt: item.updatedAt,
    }))
  }

  if (hasDesktopBridge()) {
    const designBridge = (window as { agentBridge?: { design?: DesignStorageBridge } }).agentBridge
      ?.design
    if (designBridge) {
      const manifest = await designBridge.loadManifest().catch(() => null)
      if (manifest && Array.isArray(manifest.canvases)) {
        return manifest.canvases.map((item) => ({
          id: item.id,
          name: item.name,
          active: item.id === manifest.activeCanvasId,
          updatedAt: item.updatedAt,
        }))
      }
    }
  }

  const parsed = readWebCanvasManifest()
  if (!parsed || !Array.isArray(parsed.canvases)) return []
  return parsed.canvases.map((item) => ({
    id: item.id,
    name: item.name,
    active: item.id === parsed.activeCanvasId,
    updatedAt: item.updatedAt,
  }))
}

/**
 * 若被引用的画布恰好是当前活画布，顺带导出一次 PNG 缩略预览作为多模态附图，
 * 让开发 Agent 第一轮就能直接“看见”设计稿效果而无需多跑一轮导出。
 */
export async function captureActiveCanvasAttachment(
  canvas: CanvasReference
): Promise<ChatAttachmentDto | null> {
  const bridge = getLiveBridge()
  if (!bridge?.exportPng) return null
  const active = bridge.listCanvases().find((item) => item.id === canvas.id && item.active)
  if (!active || active.nodeCount === 0) return null

  try {
    const dataUrl = await bridge.exportPng(canvas.id, undefined, 1.5)
    const comma = dataUrl.indexOf(',')
    const size = comma >= 0 ? Math.round(((dataUrl.length - comma - 1) * 3) / 4) : 0
    return {
      name: `${canvas.name}.png`,
      mediaType: 'image/png',
      dataUrl,
      size,
    }
  } catch {
    return null
  }
}
