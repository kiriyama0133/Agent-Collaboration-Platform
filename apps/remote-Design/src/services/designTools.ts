import { definePlugin, defineTool, z, type ToolImageOutput } from '@kiriyama-agent/tool-sdk'
import { adaptSdkPluginToToolProvider, toolRegistry } from '@agent/tools'
import { OPENPENCIL_BRIDGE_KEY, type OpenPencilBridge } from '../types/canvas'

function requireBridge(): OpenPencilBridge {
  const bridge = (globalThis as Record<PropertyKey, unknown>)[OPENPENCIL_BRIDGE_KEY] as
    | OpenPencilBridge
    | undefined
  if (!bridge) {
    throw new Error('OpenPencil 画布桥尚未初始化，请先打开画布。')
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
  fill: z
    .string()
    .optional()
    .describe('Semantic token (e.g. "$primary", "$surface", "$foreground") or hex color.'),
  stroke: z
    .string()
    .optional()
    .describe('Semantic token (e.g. "$border") or hex color.'),
  strokeWidth: z.number().min(0).optional(),
  radius: z.number().min(0).optional(),
  opacity: z.number().min(0).max(1).optional(),
  text: z.string().optional(),
  fontSize: z.number().positive().optional(),
  pathData: z.string().optional(),
  layoutMode: z
    .enum(['NONE', 'HORIZONTAL', 'VERTICAL'])
    .optional()
    .describe('Enable Auto Layout on a frame container.'),
  itemSpacing: z.number().min(0).optional().describe('Gap between Auto Layout children in px.'),
  padding: z.number().min(0).optional().describe('Uniform padding for Auto Layout frames in px.'),
  paddingTop: z.number().min(0).optional(),
  paddingRight: z.number().min(0).optional(),
  paddingBottom: z.number().min(0).optional(),
  paddingLeft: z.number().min(0).optional(),
  primaryAxisAlign: z.enum(['MIN', 'CENTER', 'MAX', 'SPACE_BETWEEN']).optional(),
  counterAxisAlign: z.enum(['MIN', 'CENTER', 'MAX', 'STRETCH']).optional(),
})

const pencilListCanvasesTool = defineTool({
  name: 'pencil_list_canvases',
  description: 'List all local OpenPencil canvas instances and identify which canvas is currently active.',
  parameters: z.object({}).strict(),
  execute() {
    const canvases = requireBridge().listCanvases()
    return JSON.stringify({ count: canvases.length, canvases }, null, 2)
  },
})

const pencilInspectCanvasTool = defineTool({
  name: 'pencil_inspect_canvas',
  description:
    'Inspect the node tree, dimensions, layers, and current selection of the active or specified OpenPencil canvas.',
  parameters: z
    .object({
      canvasId: z.string().optional().describe('Optional canvas ID. Omit to inspect the active canvas.'),
    })
    .strict(),
  execute(args) {
    const detail = requireBridge().inspectCanvas(args.canvasId)
    if (!detail) {
      throw new Error(args.canvasId ? `未找到画布：${args.canvasId}` : '当前没有激活的 OpenPencil 画布')
    }
    return JSON.stringify(detail, null, 2)
  },
})

const pencilUpsertNodesTool = defineTool({
  name: 'pencil_upsert_nodes',
  description: 'Create or update vector shapes, frames, text layers, or SVG path icons on the live OpenPencil canvas.',
  parameters: z
    .object({
      canvasId: z.string().optional().describe('Optional target canvas ID. Omit to edit the active canvas.'),
      nodes: z.array(nodeInputSchema).min(1).describe('Nodes to create or update.'),
    })
    .strict(),
  execute(args) {
    const updated = requireBridge().upsertNodes(args.nodes, args.canvasId)
    return JSON.stringify({ updatedCount: updated.length, nodes: updated }, null, 2)
  },
})

const pencilDeleteNodesTool = defineTool({
  name: 'pencil_delete_nodes',
  description: 'Delete one or more nodes by ID from the live OpenPencil canvas.',
  parameters: z
    .object({
      canvasId: z.string().optional().describe('Optional target canvas ID.'),
      nodeIds: z.array(z.string().min(1)).min(1).describe('IDs of nodes to remove.'),
    })
    .strict(),
  execute(args) {
    const removedCount = requireBridge().deleteNodes(args.nodeIds, args.canvasId)
    return JSON.stringify({ removedCount })
  },
})

const pencilExportAssetTool = defineTool({
  name: 'pencil_export_asset',
  description:
    'Export the OpenPencil canvas (or a single node) as SVG markup or a PNG image for visual inspection or code embedding. Omit nodeId to export the full composed canvas (recommended for visual review).',
  parameters: z
    .object({
      canvasId: z.string().optional().describe('Optional canvas ID.'),
      nodeId: z
        .string()
        .optional()
        .describe(
          'Optional node ID to export ONLY that single node (and its nested children). Omit to export the entire canvas.'
        ),
      format: z.enum(['svg', 'png']).optional().describe('Export format: svg or png.'),
    })
    .strict(),
  async execute(args) {
    const format = args.format ?? 'svg'
    const bridge = requireBridge()

    if (format === 'svg') {
      return { content: bridge.exportSvg(args.canvasId, args.nodeId) }
    }

    const dataUrl = await bridge.exportPng(args.canvasId, args.nodeId, 2)
    const comma = dataUrl.indexOf(',')
    const size = comma >= 0 ? Math.round(((dataUrl.length - comma - 1) * 3) / 4) : 0
    const image: ToolImageOutput = {
      name: `openpencil-${args.nodeId ?? args.canvasId ?? 'canvas'}.png`,
      mediaType: 'image/png',
      dataUrl,
      size,
    }
    return {
      content: `Exported OpenPencil ${args.nodeId ? `node ${args.nodeId}` : 'canvas'} as PNG.`,
      images: [image],
    }
  },
})

const pencilGetTokensTool = defineTool({
  name: 'pencil_get_tokens',
  description:
    'Get the live semantic design tokens ($bg, $surface, $border, $primary, $foreground, etc.) for the current theme. Prefer these $token names in fill/stroke instead of raw rainbow hex colors.',
  parameters: z.object({}).strict(),
  execute() {
    return JSON.stringify({ tokens: requireBridge().getTokens() }, null, 2)
  },
})

const pencilGetStyleGuideTool = defineTool({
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
      forceReload: z
        .boolean()
        .optional()
        .describe('Set true only if you need the full text again after it was already loaded in this session.'),
    })
    .strict(),
  execute(args) {
    const guide = requireBridge().getStyleGuide(args.styleKey, args.forceReload)
    return JSON.stringify(guide, null, 2)
  },
})

const pencilCheckLayoutTool = defineTool({
  name: 'pencil_check_layout',
  description:
    'Audit the current OpenPencil canvas for layout issues: text overflow, child-out-of-bounds, missing parentId nesting, overlapping siblings, or containers missing Auto Layout. Always run before exporting PNG.',
  parameters: z
    .object({
      canvasId: z.string().optional().describe('Optional canvas ID. Omit to check the active canvas.'),
    })
    .strict(),
  execute(args) {
    return JSON.stringify(requireBridge().checkLayout(args.canvasId), null, 2)
  },
})

export const openPencilBuiltinPlugin = definePlugin({
  manifest: {
    id: 'com.kiriyama.openpencil-studio',
    name: 'OpenPencil Design Tools',
    version: '1.1.0',
    description: 'Inspect, draw, audit Auto Layout, and export SVG/PNG vector assets from live OpenPencil canvases.',
    runtime: 'browser',
    config: [],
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

let registered = false

/**
 * 将 OpenPencil 5 个核心工具注册到全局联邦单例 toolRegistry：
 * 不仅 Design 页面内置 AI 对话可用，切到 Agent 工作区时也能直接调用画布工具。
 */
export function ensureOpenPencilToolsRegistered(): void {
  if (registered) return
  registered = true
  toolRegistry.register(
    adaptSdkPluginToToolProvider(openPencilBuiltinPlugin, {
      providerId: 'openpencil',
    })
  )
}
