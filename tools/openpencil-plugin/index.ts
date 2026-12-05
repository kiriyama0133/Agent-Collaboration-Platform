import { definePlugin, defineTool, z, type ToolImageOutput } from '@kiriyama-agent/tool-sdk'

export const OPENPENCIL_BRIDGE_KEY = Symbol.for('@agent/openpencil/bridge')

export interface OpenPencilPageSummary {
  id: string
  name: string
  active: boolean
  nodeCount: number
}

export interface OpenPencilNode {
  id: string
  parentId?: string
  type: 'frame' | 'rect' | 'ellipse' | 'text' | 'path'
  name: string
  x: number
  y: number
  width: number
  height: number
  fill?: string
  stroke?: string
  strokeWidth?: number
  strokeAlign?: 'INSIDE' | 'CENTER' | 'OUTSIDE'
  radius?: number
  opacity?: number
  text?: string
  fontSize?: number
  pathData?: string
  viewBox?: string
  layoutMode?: 'NONE' | 'HORIZONTAL' | 'VERTICAL' | 'GRID'
  layoutPositioning?: 'AUTO' | 'ABSOLUTE'
  itemSpacing?: number
  padding?: number
  paddingTop?: number
  paddingRight?: number
  paddingBottom?: number
  paddingLeft?: number
  primaryAxisAlign?: 'MIN' | 'CENTER' | 'MAX' | 'SPACE_BETWEEN'
  counterAxisAlign?: 'MIN' | 'CENTER' | 'MAX' | 'STRETCH'
}

export type OpenPencilNodeUpsertInput = Omit<OpenPencilNode, 'id' | 'name'> & {
  id?: string
  name?: string
  coordinateSpace?: 'local' | 'absolute'
}

export interface OpenPencilNodeReceipt extends OpenPencilNode {
  worldX: number
  worldY: number
  childIds?: string[]
  vectorVertexCount?: number
  warnings?: string[]
}

export interface OpenPencilCanvasSummary {
  id: string
  name: string
  nodeCount: number
  updatedAt: number
  active: boolean
  pages?: OpenPencilPageSummary[]
}

export interface OpenPencilCanvasDetail {
  id: string
  name: string
  infiniteCanvas: true
  activePageId: string
  activePageName: string
  pages: OpenPencilPageSummary[]
  contentBounds: { minX: number; minY: number; width: number; height: number }
  selectedNodeId: string | null
  nodes: OpenPencilNode[]
}

export interface OpenPencilBridge {
  listCanvases(): OpenPencilCanvasSummary[]
  inspectCanvas(canvasId?: string): OpenPencilCanvasDetail | null
  getDesignBundle(options?: {
    canvasId?: string
    nodeId?: string
    includeSvg?: boolean
  }): Record<string, unknown>
  createPage(
    name?: string,
    switchTo?: boolean
  ): Promise<{ id: string; name: string; active: boolean; pages: OpenPencilPageSummary[] }>
  switchTarget(target: { canvasId?: string; pageId?: string }): Promise<{
    canvasId: string
    canvasName: string
    pageId: string
    pageName: string
    pages: OpenPencilPageSummary[]
  }>
  getNodes(
    nodeIds: string[],
    canvasId?: string
  ): { nodes: OpenPencilNodeReceipt[]; notFoundIds: string[] }
  getTokens(): {
    theme: 'light' | 'dark'
    note: string
    tokens: Array<{
      token: string
      cssVar: string
      hex: string
      category: 'neutral' | 'brand' | 'status'
      description: string
    }>
  }
  getStyleGuide(
    styleKey: string,
    forceReload?: boolean
  ): {
    styleKey: string
    cached: boolean
    availableKeys: string[]
    content: string
  }
  measureText(
    text: string,
    fontSize: number,
    maxWidth?: number
  ): { width: number; height: number; lineCount: number; fontSize: number }
  checkLayout(
    canvasId?: string,
    options?: { minSeverity?: 'warning' | 'info'; rules?: string[] }
  ): {
    ok: boolean
    nodeCount: number
    issueCount: number
    issues: Array<{
      code: string
      severity: 'warning' | 'info'
      nodeId: string
      nodeName: string
      message: string
    }>
  }
  upsertNodes(nodes: OpenPencilNodeUpsertInput[], canvasId?: string): OpenPencilNodeReceipt[]
  duplicateNode(
    nodeId: string,
    offsetX: number,
    offsetY: number,
    options?: { parentId?: string; count?: number; canvasId?: string }
  ): OpenPencilNodeReceipt[]
  arrangeGrid(
    nodeIds: string[],
    options: {
      columns: number
      gapX: number
      gapY: number
      originX?: number
      originY?: number
      cellW?: number
      cellH?: number
    },
    canvasId?: string
  ): OpenPencilNodeReceipt[]
  createComponent(nodeId: string, name?: string, canvasId?: string): OpenPencilNodeReceipt
  instantiateComponent(
    componentId: string,
    x: number,
    y: number,
    options?: { parentId?: string; canvasId?: string }
  ): OpenPencilNodeReceipt
  deleteNodes(
    nodeIds: string[],
    canvasId?: string
  ): {
    removedCount: number
    removedIds: string[]
    skipped: Array<{ id: string; reason: 'not_found' | 'deleted_with_parent' }>
  }
  exportSvg(canvasId?: string, nodeId?: string): string
  exportPng(canvasId?: string, nodeId?: string, scale?: number): Promise<string>
}

export interface OpenPencilPluginConfig extends Record<string, unknown> {
  defaultExportFormat?: 'svg' | 'png'
  exportScale?: number
}

function requireBridge(): OpenPencilBridge {
  const bridge = (globalThis as Record<PropertyKey, unknown>)[OPENPENCIL_BRIDGE_KEY] as
    | OpenPencilBridge
    | undefined
  if (!bridge) {
    throw new Error('OpenPencil 画布桥尚未初始化，请先打开一次「OpenPencil 画布」微应用。')
  }
  return bridge
}

const nodeInputSchema = z.object({
  id: z.string().trim().min(1).optional(),
  parentId: z
    .string()
    .trim()
    .min(1)
    .optional()
    .describe('Optional parent frame ID. Throws an error if the parent ID does not exist.'),
  coordinateSpace: z
    .enum(['local', 'absolute'])
    .optional()
    .describe('Coordinate system for x/y when parentId is set: "local" (default) or "absolute".'),
  type: z.enum(['frame', 'rect', 'ellipse', 'text', 'path']),
  name: z.string().trim().min(1).optional(),
  x: z.number(),
  y: z.number(),
  width: z.number().positive(),
  height: z.number().positive(),
  fill: z.string().optional(),
  stroke: z.string().optional(),
  strokeWidth: z.number().min(0).optional(),
  strokeAlign: z.enum(['INSIDE', 'CENTER', 'OUTSIDE']).optional(),
  radius: z.number().min(0).optional(),
  opacity: z.number().min(0).max(1).optional(),
  text: z.string().optional(),
  fontSize: z.number().positive().optional(),
  pathData: z.string().optional(),
  viewBox: z.string().optional(),
  layoutMode: z.enum(['NONE', 'HORIZONTAL', 'VERTICAL']).optional(),
  layoutPositioning: z.enum(['AUTO', 'ABSOLUTE']).optional(),
  itemSpacing: z.number().min(0).optional(),
  padding: z.number().min(0).optional(),
  paddingTop: z.number().min(0).optional(),
  paddingRight: z.number().min(0).optional(),
  paddingBottom: z.number().min(0).optional(),
  paddingLeft: z.number().min(0).optional(),
  primaryAxisAlign: z.enum(['MIN', 'CENTER', 'MAX', 'SPACE_BETWEEN']).optional(),
  counterAxisAlign: z.enum(['MIN', 'CENTER', 'MAX', 'STRETCH']).optional(),
})

export const pencilListCanvasesTool = defineTool<Record<string, never>, OpenPencilPluginConfig>({
  name: 'pencil_list_canvases',
  appIds: ['remote-design', 'remote-agent'],
  description:
    'List all local OpenPencil canvas instances AND all pages inside the active canvas (with active state and node counts).',
  parameters: z.object({}).strict(),
  execute(_args, context) {
    context.logger.info('Listing OpenPencil canvases and pages')
    const canvases = requireBridge().listCanvases()
    return JSON.stringify({ count: canvases.length, canvases }, null, 2)
  },
})

export const pencilCreatePageTool = defineTool({
  name: 'pencil_create_page',
  description:
    'Create a new Page inside the active OpenPencil document (and switch to it by default) to organize multi-page flows or UI kits.',
  parameters: z
    .object({
      name: z.string().trim().min(1).optional().describe('Optional page name.'),
      switchTo: z.boolean().optional().describe('Immediately switch to the new page (default true).'),
    })
    .strict(),
  async execute(args) {
    return JSON.stringify(await requireBridge().createPage(args.name, args.switchTo ?? true), null, 2)
  },
})

export const pencilSwitchPageTool = defineTool({
  name: 'pencil_switch_page',
  description:
    'Switch the active Page (pageId) within the current canvas or switch to another Canvas instance (canvasId).',
  parameters: z
    .object({
      canvasId: z.string().trim().min(1).optional().describe('Optional target canvas ID.'),
      pageId: z.string().trim().min(1).optional().describe('Optional target page ID.'),
    })
    .strict(),
  async execute(args) {
    return JSON.stringify(await requireBridge().switchTarget(args), null, 2)
  },
})

export const pencilInspectCanvasTool = defineTool({
  name: 'pencil_inspect_canvas',
  appIds: ['remote-design', 'remote-agent'],
  description:
    'Inspect the full node tree, pages, content bounds, and current selection of the active OpenPencil canvas.',
  parameters: z
    .object({
      canvasId: z.string().optional().describe('Optional active canvas ID.'),
    })
    .strict(),
  execute(args) {
    const detail = requireBridge().inspectCanvas(args.canvasId)
    if (!detail) {
      throw new Error(args.canvasId ? `未找到画布：${args.canvasId}` : '当前没有激活的 OpenPencil 画布')
    }
    return JSON.stringify(detail)
  },
})

export const pencilGetDesignBundleTool = defineTool({
  name: 'pencil_get_design_bundle',
  appIds: ['remote-design', 'remote-agent'],
  description:
    'One-shot design handoff tool: returns the hierarchical nested node tree, live semantic tokens, clean SVG markup, and optional PNG preview in a single call.',
  parameters: z
    .object({
      canvasId: z.string().optional(),
      nodeId: z.string().optional(),
      includeSvg: z.boolean().optional(),
      includePreview: z.boolean().optional(),
    })
    .strict(),
  async execute(args) {
    const bridge = requireBridge()
    const bundle = bridge.getDesignBundle({
      canvasId: args.canvasId,
      nodeId: args.nodeId,
      includeSvg: args.includeSvg ?? true,
    })

    const images: ToolImageOutput[] = []
    if (args.includePreview !== false) {
      try {
        const dataUrl = await bridge.exportPng(args.canvasId, args.nodeId, 1.5)
        const comma = dataUrl.indexOf(',')
        const size = comma >= 0 ? Math.round(((dataUrl.length - comma - 1) * 3) / 4) : 0
        images.push({
          name: `bundle-${args.nodeId ?? args.canvasId ?? 'canvas'}.png`,
          mediaType: 'image/png',
          dataUrl,
          size,
        })
      } catch {
        // 预览失败不影响结构与 SVG 一次性返回
      }
    }

    return {
      content: JSON.stringify(bundle),
      ...(images.length > 0 ? { images } : {}),
    }
  },
})

export const pencilGetNodeTool = defineTool({
  name: 'pencil_get_node',
  appIds: ['remote-design', 'remote-agent'],
  description:
    'Read exact post-layout persisted state for one or more node IDs (local x/y, worldX/worldY, width/height, resolved fill/stroke, childIds, vectorVertexCount).',
  parameters: z
    .object({
      canvasId: z.string().optional().describe('Optional active canvas ID.'),
      nodeIds: z.array(z.string().min(1)).min(1).describe('Node IDs to inspect.'),
    })
    .strict(),
  execute(args) {
    return JSON.stringify(requireBridge().getNodes(args.nodeIds, args.canvasId))
  },
})

export const pencilMeasureTextTool = defineTool({
  name: 'pencil_measure_text',
  description:
    'Measure exact rendered pixel width, height, and lineCount of text at a given fontSize (and optional maxWidth).',
  parameters: z
    .object({
      text: z.string().describe('Text string to measure.'),
      fontSize: z.number().positive().describe('Font size in px.'),
      maxWidth: z.number().positive().optional().describe('Optional max width for wrapping.'),
    })
    .strict(),
  execute(args) {
    return JSON.stringify(requireBridge().measureText(args.text, args.fontSize, args.maxWidth), null, 2)
  },
})

export const pencilGetTokensTool = defineTool({
  name: 'pencil_get_tokens',
  appIds: ['remote-design', 'remote-agent'],
  description:
    'Get the live semantic design tokens ($bg, $surface, $border, $primary, $foreground, etc.) along with theme mode and neutral vs brand guidance.',
  parameters: z.object({}).strict(),
  execute() {
    return JSON.stringify(requireBridge().getTokens(), null, 2)
  },
})

export const pencilGetStyleGuideTool = defineTool({
  name: 'pencil_get_style_guide',
  description:
    'Load a concise aesthetic & layout style guide on demand before drawing (cached per session).',
  parameters: z
    .object({
      styleKey: z
        .string()
        .trim()
        .min(1)
        .describe(
          'Style profile key: saas-clean, dense-workbench, editorial-showcase, wireframe-sketch, or polish-antipatterns.'
        ),
      forceReload: z.boolean().optional().describe('Force full text reload in the same session.'),
    })
    .strict(),
  execute(args) {
    return JSON.stringify(requireBridge().getStyleGuide(args.styleKey, args.forceReload), null, 2)
  },
})

export const pencilUpsertNodesTool = defineTool({
  name: 'pencil_upsert_nodes',
  description:
    'Create or update vector shapes, frames, text layers, or SVG paths on an OpenPencil canvas. Returns real post-layout read-back snapshots with warnings.',
  parameters: z
    .object({
      canvasId: z.string().optional().describe('Optional active canvas ID.'),
      nodes: z.array(nodeInputSchema).min(1).describe('Nodes to create or update.'),
    })
    .strict(),
  execute(args) {
    const receipts = requireBridge().upsertNodes(args.nodes, args.canvasId)
    return JSON.stringify({ updatedCount: receipts.length, nodes: receipts })
  },
})

export const pencilDuplicateNodeTool = defineTool({
  name: 'pencil_duplicate_node',
  description:
    'Deep-clone an existing node (and its children) one or more times with cumulative offsetX/offsetY.',
  parameters: z
    .object({
      canvasId: z.string().optional(),
      nodeId: z.string().trim().min(1),
      offsetX: z.number(),
      offsetY: z.number(),
      parentId: z.string().trim().min(1).optional(),
      count: z.number().int().min(1).max(20).optional(),
    })
    .strict(),
  execute(args) {
    const copies = requireBridge().duplicateNode(args.nodeId, args.offsetX, args.offsetY, {
      parentId: args.parentId,
      count: args.count,
      canvasId: args.canvasId,
    })
    return JSON.stringify({ createdCount: copies.length, nodes: copies }, null, 2)
  },
})

export const pencilArrangeGridTool = defineTool({
  name: 'pencil_arrange_grid',
  description: 'Batch-arrange an array of existing nodes into a clean multi-column grid.',
  parameters: z
    .object({
      canvasId: z.string().optional(),
      nodeIds: z.array(z.string().min(1)).min(1),
      columns: z.number().int().min(1),
      gapX: z.number().min(0),
      gapY: z.number().min(0),
      originX: z.number().optional(),
      originY: z.number().optional(),
      cellW: z.number().positive().optional(),
      cellH: z.number().positive().optional(),
    })
    .strict(),
  execute(args) {
    const arranged = requireBridge().arrangeGrid(
      args.nodeIds,
      {
        columns: args.columns,
        gapX: args.gapX,
        gapY: args.gapY,
        originX: args.originX,
        originY: args.originY,
        cellW: args.cellW,
        cellH: args.cellH,
      },
      args.canvasId
    )
    return JSON.stringify({ arrangedCount: arranged.length, nodes: arranged }, null, 2)
  },
})

export const pencilCreateComponentTool = defineTool({
  name: 'pencil_create_component',
  description: 'Convert an existing frame or node into a reusable Component.',
  parameters: z
    .object({
      canvasId: z.string().optional(),
      nodeId: z.string().trim().min(1),
      name: z.string().trim().min(1).optional(),
    })
    .strict(),
  execute(args) {
    return JSON.stringify(requireBridge().createComponent(args.nodeId, args.name, args.canvasId), null, 2)
  },
})

export const pencilInstantiateComponentTool = defineTool({
  name: 'pencil_instantiate_component',
  description: 'Create a reusable Instance of an existing Component at (x, y).',
  parameters: z
    .object({
      canvasId: z.string().optional(),
      componentId: z.string().trim().min(1),
      x: z.number(),
      y: z.number(),
      parentId: z.string().trim().min(1).optional(),
    })
    .strict(),
  execute(args) {
    return JSON.stringify(
      requireBridge().instantiateComponent(args.componentId, args.x, args.y, {
        parentId: args.parentId,
        canvasId: args.canvasId,
      }),
      null,
      2
    )
  },
})

export const pencilDeleteNodesTool = defineTool({
  name: 'pencil_delete_nodes',
  description:
    'Batch delete one or more nodes by ID from an OpenPencil canvas. Returns removedIds and skipped IDs with reasons.',
  parameters: z
    .object({
      canvasId: z.string().optional(),
      nodeIds: z.array(z.string().min(1)).min(1),
    })
    .strict(),
  execute(args) {
    return JSON.stringify(requireBridge().deleteNodes(args.nodeIds, args.canvasId), null, 2)
  },
})

export const pencilCheckLayoutTool = defineTool({
  name: 'pencil_check_layout',
  description:
    'Audit the current OpenPencil canvas for layout issues. Supports filtering by minSeverity or rules.',
  parameters: z
    .object({
      canvasId: z.string().optional(),
      minSeverity: z.enum(['warning', 'info']).optional(),
      rules: z.array(z.string().min(1)).optional(),
    })
    .strict(),
  execute(args) {
    return JSON.stringify(
      requireBridge().checkLayout(args.canvasId, {
        minSeverity: args.minSeverity,
        rules: args.rules,
      }),
      null,
      2
    )
  },
})

export const pencilRenderPreviewTool = defineTool({
  name: 'pencil_render_preview',
  appIds: ['remote-design', 'remote-agent'],
  description:
    'Render a multimodal PNG visual preview of the full canvas (omit nodeId) or a specific card/frame (pass nodeId).',
  parameters: z
    .object({
      canvasId: z.string().optional(),
      nodeId: z.string().optional(),
      scale: z.number().min(1).max(3).optional(),
    })
    .strict(),
  async execute(args) {
    const scale = args.scale ?? 1.5
    const dataUrl = await requireBridge().exportPng(args.canvasId, args.nodeId, scale)
    const comma = dataUrl.indexOf(',')
    const size = comma >= 0 ? Math.round(((dataUrl.length - comma - 1) * 3) / 4) : 0
    const image: ToolImageOutput = {
      name: `preview-${args.nodeId ?? 'canvas'}.png`,
      mediaType: 'image/png',
      dataUrl,
      size,
    }
    return {
      content: `Rendered visual PNG preview of ${args.nodeId ? `node ${args.nodeId}` : 'full canvas'} (${scale}x, ${size} bytes).`,
      images: [image],
    }
  },
})

export const pencilExportAssetTool = defineTool({
  name: 'pencil_export_asset',
  appIds: ['remote-design', 'remote-agent'],
  description:
    'Export an OpenPencil canvas (or a single node) as SVG markup or a PNG image for visual inspection or embedding in code. Omit nodeId to export the full composed canvas.',
  parameters: z
    .object({
      canvasId: z.string().optional(),
      nodeId: z.string().optional(),
      format: z.enum(['svg', 'png']).optional(),
    })
    .strict(),
  async execute(args, context) {
    const config = context.config as OpenPencilPluginConfig
    const format = args.format ?? config.defaultExportFormat ?? 'svg'
    const bridge = requireBridge()

    if (format === 'svg') {
      return { content: bridge.exportSvg(args.canvasId, args.nodeId) }
    }

    const scale =
      typeof config.exportScale === 'number' && Number.isFinite(config.exportScale)
        ? Math.min(3, Math.max(1, config.exportScale))
        : 2
    const dataUrl = await bridge.exportPng(args.canvasId, args.nodeId, scale)
    const comma = dataUrl.indexOf(',')
    const size = comma >= 0 ? Math.round(((dataUrl.length - comma - 1) * 3) / 4) : 0
    const image: ToolImageOutput = {
      name: `openpencil-${args.nodeId ?? args.canvasId ?? 'canvas'}.png`,
      mediaType: 'image/png',
      dataUrl,
      size,
    }

    return {
      content: `Exported OpenPencil ${args.nodeId ? `node ${args.nodeId}` : 'canvas'} as PNG (${scale}x).`,
      images: [image],
    }
  },
})

export const openPencilPlugin = definePlugin<OpenPencilPluginConfig>({
  manifest: {
    id: 'com.kiriyama.openpencil-studio',
    name: 'OpenPencil Design Tools',
    version: '1.2.0',
    description:
      'Multi-page vector design, Auto Layout, text measurement, component reuse, layout auditing, and PNG/SVG export for OpenPencil canvases.',
    icon: 'icon.svg',
    author: 'Kiriyama Agent',
    runtime: 'browser',
    platforms: ['desktop', 'browser'],
    appIds: ['remote-design'],
    config: [
      {
        key: 'defaultExportFormat',
        label: 'Default Export Format (svg / png)',
        type: 'string',
        required: false,
        defaultValue: 'svg',
      },
      {
        key: 'exportScale',
        label: 'PNG Export Scale (1 - 3)',
        type: 'number',
        required: false,
        defaultValue: 2,
      },
    ],
    skills: [
      {
        name: 'openpencil-design',
        description:
          'Use when reading, drawing, modifying, or exporting icons, diagrams, and UI mockups from OpenPencil canvases.',
        file: 'skills/openpencil-design/SKILL.md',
        mode: 'on-demand',
      },
    ],
  },
  tools: [
    pencilListCanvasesTool,
    pencilCreatePageTool,
    pencilSwitchPageTool,
    pencilInspectCanvasTool,
    pencilGetDesignBundleTool,
    pencilGetNodeTool,
    pencilMeasureTextTool,
    pencilGetTokensTool,
    pencilGetStyleGuideTool,
    pencilUpsertNodesTool,
    pencilDuplicateNodeTool,
    pencilArrangeGridTool,
    pencilCreateComponentTool,
    pencilInstantiateComponentTool,
    pencilDeleteNodesTool,
    pencilCheckLayoutTool,
    pencilRenderPreviewTool,
    pencilExportAssetTool,
  ],
})

export default openPencilPlugin
