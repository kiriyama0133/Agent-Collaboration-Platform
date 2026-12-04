import { definePlugin, defineTool, z, type ToolImageOutput } from '@kiriyama-agent/tool-sdk'

export const OPENPENCIL_BRIDGE_KEY = Symbol.for('@agent/openpencil/bridge')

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
  radius?: number
  opacity?: number
  text?: string
  fontSize?: number
  pathData?: string
  layoutMode?: 'NONE' | 'HORIZONTAL' | 'VERTICAL'
  itemSpacing?: number
  padding?: number
  paddingTop?: number
  paddingRight?: number
  paddingBottom?: number
  paddingLeft?: number
  primaryAxisAlign?: 'MIN' | 'CENTER' | 'MAX' | 'SPACE_BETWEEN'
  counterAxisAlign?: 'MIN' | 'CENTER' | 'MAX' | 'STRETCH'
}

export interface OpenPencilCanvasSummary {
  id: string
  name: string
  width: number
  height: number
  nodeCount: number
  updatedAt: number
  active: boolean
}

export interface OpenPencilCanvasDetail {
  id: string
  name: string
  width: number
  height: number
  background: string
  selectedNodeId: string | null
  nodes: OpenPencilNode[]
}

export interface OpenPencilBridge {
  listCanvases(): OpenPencilCanvasSummary[]
  inspectCanvas(canvasId?: string): OpenPencilCanvasDetail | null
  getTokens(): Array<{ token: string; cssVar: string; hex: string; description: string }>
  getStyleGuide(styleKey: string, forceReload?: boolean): {
    styleKey: string
    cached: boolean
    availableKeys: string[]
    content: string
  }
  checkLayout(canvasId?: string): {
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
  upsertNodes(nodes: Array<Omit<OpenPencilNode, 'id' | 'name'> & { id?: string; name?: string }>, canvasId?: string): OpenPencilNode[]
  deleteNodes(nodeIds: string[], canvasId?: string): number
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
    .describe('Optional parent frame ID to nest this node inside (x/y become relative to the parent).'),
  type: z.enum(['frame', 'rect', 'ellipse', 'text', 'path']),
  name: z.string().trim().min(1).optional(),
  x: z.number(),
  y: z.number(),
  width: z.number().positive(),
  height: z.number().positive(),
  fill: z.string().optional(),
  stroke: z.string().optional(),
  strokeWidth: z.number().min(0).optional(),
  radius: z.number().min(0).optional(),
  opacity: z.number().min(0).max(1).optional(),
  text: z.string().optional(),
  fontSize: z.number().positive().optional(),
  pathData: z.string().optional(),
  layoutMode: z.enum(['NONE', 'HORIZONTAL', 'VERTICAL']).optional(),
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
  description: 'List all local OpenPencil canvas instances and identify which canvas is currently active.',
  parameters: z.object({}).strict(),
  execute(_args, context) {
    context.logger.info('Listing OpenPencil canvases')
    const canvases = requireBridge().listCanvases()
    return JSON.stringify({ count: canvases.length, canvases }, null, 2)
  },
})

export const pencilInspectCanvasTool = defineTool({
  name: 'pencil_inspect_canvas',
  description:
    'Inspect the node tree, dimensions, layers, and current selection of the active or specified OpenPencil canvas.',
  parameters: z
    .object({
      canvasId: z.string().optional().describe('Optional canvas ID. Omit to inspect the active canvas.'),
    })
    .strict(),
  execute(args, context) {
    context.logger.info(`Inspecting OpenPencil canvas: ${args.canvasId ?? 'active'}`)
    const detail = requireBridge().inspectCanvas(args.canvasId)
    if (!detail) {
      throw new Error(args.canvasId ? `未找到画布：${args.canvasId}` : '当前没有激活的 OpenPencil 画布')
    }
    return JSON.stringify(detail, null, 2)
  },
})

export const pencilUpsertNodesTool = defineTool({
  name: 'pencil_upsert_nodes',
  description: 'Create or update vector shapes, frames, text layers, or SVG path icons on an OpenPencil canvas.',
  parameters: z
    .object({
      canvasId: z.string().optional().describe('Optional target canvas ID. Omit to edit the active canvas.'),
      nodes: z.array(nodeInputSchema).min(1).describe('Nodes to create or update.'),
    })
    .strict(),
  execute(args, context) {
    context.logger.info(`Upserting ${args.nodes.length} nodes on OpenPencil canvas`)
    const updated = requireBridge().upsertNodes(args.nodes, args.canvasId)
    return JSON.stringify({ updatedCount: updated.length, nodes: updated }, null, 2)
  },
})

export const pencilDeleteNodesTool = defineTool({
  name: 'pencil_delete_nodes',
  description: 'Delete one or more nodes by ID from an OpenPencil canvas.',
  parameters: z
    .object({
      canvasId: z.string().optional().describe('Optional target canvas ID.'),
      nodeIds: z.array(z.string().min(1)).min(1).describe('IDs of nodes to remove.'),
    })
    .strict(),
  execute(args, context) {
    context.logger.info(`Deleting ${args.nodeIds.length} nodes from OpenPencil canvas`)
    const removedCount = requireBridge().deleteNodes(args.nodeIds, args.canvasId)
    return JSON.stringify({ removedCount })
  },
})

export const pencilExportAssetTool = defineTool({
  name: 'pencil_export_asset',
  description:
    'Export an OpenPencil canvas (or a single node) as SVG markup or a PNG image for visual inspection or embedding in code. Omit nodeId to export the full composed canvas (recommended for visual review).',
  parameters: z
    .object({
      canvasId: z.string().optional().describe('Optional canvas ID. Omit to export the active canvas.'),
      nodeId: z
        .string()
        .optional()
        .describe(
          'Optional node ID to export ONLY that single node (and its nested children). Omit to export the entire canvas.'
        ),
      format: z.enum(['svg', 'png']).optional().describe('Export format (svg or png).'),
    })
    .strict(),
  async execute(args, context) {
    const config = context.config as OpenPencilPluginConfig
    const format = args.format ?? config.defaultExportFormat ?? 'svg'
    const bridge = requireBridge()

    if (format === 'svg') {
      const svg = bridge.exportSvg(args.canvasId, args.nodeId)
      return { content: svg }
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

export const pencilGetTokensTool = defineTool({
  name: 'pencil_get_tokens',
  description:
    'Get the live semantic design tokens ($bg, $surface, $border, $primary, $foreground, etc.) for the current theme. Prefer these $token names in fill/stroke instead of raw rainbow hex colors.',
  parameters: z.object({}).strict(),
  execute() {
    return JSON.stringify({ tokens: requireBridge().getTokens() }, null, 2)
  },
})

export const pencilGetStyleGuideTool = defineTool({
  name: 'pencil_get_style_guide',
  description:
    'Load a concise aesthetic & layout style guide on demand before drawing (cached per session). Call once with styleKey: saas-clean | dense-workbench | editorial-showcase | wireframe-sketch | polish-antipatterns.',
  parameters: z
    .object({
      styleKey: z
        .string()
        .trim()
        .min(1)
        .describe(
          'Style profile key: saas-clean, dense-workbench, editorial-showcase, wireframe-sketch, or polish-antipatterns.'
        ),
      forceReload: z.boolean().optional().describe('Set true only if you need the full text again in this session.'),
    })
    .strict(),
  execute(args) {
    return JSON.stringify(requireBridge().getStyleGuide(args.styleKey, args.forceReload), null, 2)
  },
})

export const pencilCheckLayoutTool = defineTool({
  name: 'pencil_check_layout',
  description:
    'Audit the current OpenPencil canvas for layout issues: text overflow, child-out-of-bounds, missing parentId nesting, overlapping siblings, or containers missing Auto Layout.',
  parameters: z
    .object({
      canvasId: z.string().optional().describe('Optional canvas ID. Omit to check the active canvas.'),
    })
    .strict(),
  execute(args) {
    return JSON.stringify(requireBridge().checkLayout(args.canvasId), null, 2)
  },
})

export const openPencilPlugin = definePlugin<OpenPencilPluginConfig>({
  manifest: {
    id: 'com.kiriyama.openpencil-studio',
    name: 'OpenPencil Design Tools',
    version: '1.1.0',
    description:
      'Inspect, draw, update, and export SVG/PNG vector assets from live OpenPencil canvas instances.',
    icon: 'icon.svg',
    author: 'Kiriyama Agent',
    runtime: 'browser',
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
    pencilInspectCanvasTool,
    pencilGetTokensTool,
    pencilGetStyleGuideTool,
    pencilUpsertNodesTool,
    pencilDeleteNodesTool,
    pencilCheckLayoutTool,
    pencilExportAssetTool,
  ],
})

export default openPencilPlugin
