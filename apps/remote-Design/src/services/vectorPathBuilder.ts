import type { Editor } from '@open-pencil/core'
import {
  createVectorFrameChildren,
  resolveVectorFramePlacement,
  svgToVectorPaths,
  type VectorizedPath,
} from '@open-pencil/core/vector'
import { resolveColorInput, rgbaToHex } from './designTokens'

export interface VectorPathOptions {
  fill?: string
  stroke?: string
  strokeWidth?: number
  strokeAlign?: 'INSIDE' | 'CENTER' | 'OUTSIDE'
  viewBox?: string
}

function escapeXmlAttr(value: string): string {
  return value.replaceAll('&', '&amp;').replaceAll('"', '&quot;').replaceAll('<', '&lt;').replaceAll('>', '&gt;')
}

function normalizePaintHex(raw?: string): string | undefined {
  if (!raw) return undefined
  const trimmed = raw.trim().toLowerCase()
  if (!trimmed || trimmed === 'none' || trimmed === 'transparent') return 'none'
  const rgba = resolveColorInput(raw)
  return rgba ? rgbaToHex(rgba) : raw.trim()
}

export function buildSvgMarkup(
  pathData: string,
  width: number,
  height: number,
  options: VectorPathOptions
): string {
  const trimmed = pathData.trim()
  if (trimmed.startsWith('<svg')) {
    return trimmed
  }

  const fillHex = normalizePaintHex(options.fill)
  const strokeHex = normalizePaintHex(options.stroke)
  const strokeWidth = options.strokeWidth ?? (strokeHex && strokeHex !== 'none' ? 1.75 : 0)

  // 仅传 stroke 时默认 fill="none"（典型线性图标）；未传 fill 也未传 stroke 时默认 currentColor
  const fillAttr = fillHex ?? (strokeHex && strokeHex !== 'none' ? 'none' : 'currentColor')
  const strokeAttr = strokeHex ?? 'none'
  const viewBox = options.viewBox?.trim() || `0 0 ${Math.max(1, width)} ${Math.max(1, height)}`

  return `<svg xmlns="http://www.w3.org/2000/svg" viewBox="${escapeXmlAttr(viewBox)}"><path d="${escapeXmlAttr(trimmed)}" fill="${escapeXmlAttr(fillAttr)}" stroke="${escapeXmlAttr(strokeAttr)}" stroke-width="${strokeWidth}" stroke-linecap="round" stroke-linejoin="round" /></svg>`
}

function buildExplicitPaints(options: VectorPathOptions): {
  fills?: VectorizedPath['fills']
  strokes?: VectorizedPath['strokes']
} {
  const result: { fills?: VectorizedPath['fills']; strokes?: VectorizedPath['strokes'] } = {}

  if (options.fill !== undefined) {
    const trimmed = options.fill.trim().toLowerCase()
    if (trimmed === 'none' || trimmed === 'transparent') {
      result.fills = []
    } else {
      const color = resolveColorInput(options.fill)
      if (color) {
        result.fills = [{ type: 'SOLID', color, opacity: 1, visible: true }]
      }
    }
  }

  if (options.stroke !== undefined) {
    const trimmed = options.stroke.trim().toLowerCase()
    if (trimmed === 'none' || trimmed === 'transparent') {
      result.strokes = []
    } else {
      const color = resolveColorInput(options.stroke)
      if (color) {
        result.strokes = [
          {
            type: 'SOLID',
            color,
            weight: options.strokeWidth ?? 1.75,
            opacity: 1,
            visible: true,
            align: options.strokeAlign ?? 'CENTER',
          },
        ]
      }
    }
  }

  return result
}

/**
 * 将 SVG path `d` 字符串或完整 `<svg>...</svg>` 转为真正的 OpenPencil VECTOR / FRAME 矢量节点，
 * 严禁回退成 STAR 占位图形。
 */
export function createVectorNodeFromPathData(
  editor: Editor,
  params: {
    x: number
    y: number
    width: number
    height: number
    parentId?: string
    name?: string
    opacity?: number
    pathData: string
    options: VectorPathOptions
  }
): string {
  const svgMarkup = buildSvgMarkup(params.pathData, params.width, params.height, params.options)
  const fallbackColor =
    normalizePaintHex(params.options.fill) ??
    normalizePaintHex(params.options.stroke) ??
    '#111111'
  const vectorized = svgToVectorPaths(
    svgMarkup,
    { width: params.width, height: params.height },
    {
      defaultColor: fallbackColor === 'none' ? '#111111' : fallbackColor,
      preserveAspectRatio: true,
    }
  )

  if (!vectorized || vectorized.paths.length === 0) {
    throw new Error(`无法解析 SVG 矢量路径（${params.name ?? 'path'}），请检查 pathData 语法是否合法`)
  }

  // 多路径（如完整 <svg> 图标或复合图表）：用透明 Frame 承载全部矢量子路径
  if (vectorized.paths.length > 1) {
    const frameId = editor.createShape(
      'FRAME',
      params.x,
      params.y,
      params.width,
      params.height,
      params.parentId,
      params.name ?? 'Vector'
    )
    editor.updateNode(frameId, {
      fills: [],
      strokes: [],
      clipsContent: false,
      opacity: params.opacity ?? 1,
    })
    const placement = resolveVectorFramePlacement(
      { x: params.x, y: params.y, width: params.width, height: params.height, rotation: 0 },
      vectorized.contentBounds
    )
    createVectorFrameChildren(editor.graph, frameId, vectorized, placement)
    return frameId
  }

  // 单路径：直接创建真正的 VECTOR 节点并写入 vectorNetwork
  const vec = vectorized.paths[0]
  const id = editor.createShape(
    'VECTOR',
    params.x,
    params.y,
    params.width,
    params.height,
    params.parentId,
    params.name ?? 'Vector'
  )
  const explicit = buildExplicitPaints(params.options)
  editor.updateNode(id, {
    vectorNetwork: vec.vectorNetwork,
    fillGeometry: [],
    strokeGeometry: [],
    fills: explicit.fills ?? vec.fills,
    strokes: explicit.strokes ?? vec.strokes,
    strokeCap: 'ROUND',
    strokeJoin: 'ROUND',
    opacity: params.opacity ?? 1,
  })
  return id
}

export function updateVectorNodePathData(
  editor: Editor,
  nodeId: string,
  width: number,
  height: number,
  pathData: string,
  options: VectorPathOptions
): void {
  const existing = editor.getNode(nodeId)
  const svgMarkup = buildSvgMarkup(pathData, width, height, options)
  const fallbackColor = normalizePaintHex(options.fill) ?? normalizePaintHex(options.stroke) ?? '#111111'
  const vectorized = svgToVectorPaths(
    svgMarkup,
    { width, height },
    {
      defaultColor: fallbackColor === 'none' ? '#111111' : fallbackColor,
      preserveAspectRatio: true,
    }
  )

  if (!vectorized || vectorized.paths.length === 0) {
    throw new Error(`无法解析更新后的 SVG pathData（节点 ${nodeId}）`)
  }

  const vec = vectorized.paths[0]
  const explicit = buildExplicitPaints(options)
  const rawSvg = pathData.trim().startsWith('<svg')
  // PATCH 语义：纯 path d 更新且未显式传 fill/stroke 时，保留节点原有着色，防止意外重置颜色
  editor.updateNode(nodeId, {
    vectorNetwork: vec.vectorNetwork,
    fillGeometry: [],
    strokeGeometry: [],
    fills: explicit.fills ?? (rawSvg ? vec.fills : (existing?.fills ?? vec.fills)),
    strokes: explicit.strokes ?? (rawSvg ? vec.strokes : (existing?.strokes ?? vec.strokes)),
    strokeCap: 'ROUND',
    strokeJoin: 'ROUND',
  })
}
