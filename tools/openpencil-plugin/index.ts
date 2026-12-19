import {
  definePlugin,
  defineTool,
  z,
  type ToolContext,
  type ToolImageOutput,
} from '@kiriyama-agent/plugin-tool'
import { getPluginStyleGuide } from './styleGuides'
import { buildKnowledgeMapNodes } from './knowledgeMap'
import {
  OPENPENCIL_BRIDGE_CAPABILITY_ID,
  openpencilAgentCanvasPickerExtension,
  openpencilStudyKnowledgeMapExtension,
} from './ui/index'

export { OPENPENCIL_BRIDGE_CAPABILITY_ID }

export type OpenPencilResponseMode = 'summary' | 'full'
export type OpenPencilTextAlign = 'LEFT' | 'CENTER' | 'RIGHT' | 'JUSTIFIED'
export type OpenPencilTextVerticalAlign = 'TOP' | 'CENTER' | 'BOTTOM'
export type OpenPencilTextAutoResize = 'NONE' | 'HEIGHT' | 'WIDTH_AND_HEIGHT'
export type OpenPencilLayoutSizing = 'FIXED' | 'HUG' | 'FILL'
export type OpenPencilLayoutAlignSelf = 'AUTO' | 'MIN' | 'CENTER' | 'MAX' | 'STRETCH' | 'BASELINE'
export type OpenPencilConstraintType = 'MIN' | 'CENTER' | 'MAX' | 'STRETCH' | 'SCALE'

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
  clipsContent?: boolean
  text?: string
  fontSize?: number
  fontWeight?: number
  fontFamily?: string
  italic?: boolean
  textAlign?: OpenPencilTextAlign
  verticalAlign?: OpenPencilTextVerticalAlign
  textAutoResize?: OpenPencilTextAutoResize
  lineHeight?: number
  letterSpacing?: number
  maxLines?: number
  pathData?: string
  viewBox?: string
  layoutMode?: 'NONE' | 'HORIZONTAL' | 'VERTICAL' | 'GRID'
  layoutPositioning?: 'AUTO' | 'ABSOLUTE'
  layoutGrow?: number
  layoutAlignSelf?: OpenPencilLayoutAlignSelf
  widthSizing?: OpenPencilLayoutSizing
  heightSizing?: OpenPencilLayoutSizing
  horizontalConstraint?: OpenPencilConstraintType
  verticalConstraint?: OpenPencilConstraintType
  itemSpacing?: number
  padding?: number
  paddingTop?: number
  paddingRight?: number
  paddingBottom?: number
  paddingLeft?: number
  primaryAxisAlign?: 'MIN' | 'CENTER' | 'MAX' | 'SPACE_BETWEEN'
  counterAxisAlign?: 'MIN' | 'CENTER' | 'MAX' | 'STRETCH'
}

export interface OpenPencilNodeReceipt extends OpenPencilNode {
  action?: 'created' | 'updated' | 'cloned' | 'reparented'
  tempId?: string
  worldX: number
  worldY: number
  childIds?: string[]
  vectorVertexCount?: number
  warnings?: string[]
}

export interface OpenPencilNodeSummaryItem {
  id: string
  tempId?: string
  action: 'created' | 'updated' | 'cloned' | 'reparented'
  name: string
  worldX: number
  worldY: number
  width: number
  height: number
  warnings?: string[]
}

export interface OpenPencilMutationBatchResult {
  dryRun: boolean
  createdCount: number
  updatedCount: number
  idMap?: Record<string, string>
  warnings: string[]
  nodes: OpenPencilNodeSummaryItem[] | OpenPencilNodeReceipt[]
}

export interface OpenPencilBridge {
  listCanvases(): Array<{
    id: string
    name: string
    nodeCount: number
    updatedAt: number
    active: boolean
    pages?: OpenPencilPageSummary[]
  }>
  inspectCanvas(canvasId?: string): Record<string, unknown> | null
  queryNodes(options?: {
    canvasId?: string
    filter?: {
      ancestorId?: string
      types?: Array<'frame' | 'rect' | 'ellipse' | 'text' | 'path' | 'component' | 'instance'>
      namePattern?: string
      textPattern?: string
    }
    fields?: string[]
    limit?: number
  }): {
    totalMatched: number
    returnedCount: number
    truncated: boolean
    nodes: Array<Record<string, unknown>>
  }
  getDesignBundle(options?: {
    canvasId?: string
    nodeId?: string
    includeSvg?: boolean
    maxDepth?: number
  }): Record<string, unknown>
  createCanvas(name?: string): Promise<{ id: string; name: string }>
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
  getTokens(): Record<string, unknown>
  getStyleGuide?(styleKey: string, forceReload?: boolean): Record<string, unknown>
  measureText(
    text: string,
    fontSize: number,
    maxWidth?: number,
    fontWeight?: number,
    lineHeight?: number
  ): { width: number; height: number; lineCount: number; fontSize: number }
  measureTexts(
    items: Array<{
      key?: string
      text: string
      fontSize: number
      fontWeight?: number
      lineHeight?: number
      maxWidth?: number
    }>
  ): Array<{ key?: string; width: number; height: number; lineCount: number; fontSize: number }>
  checkLayout(
    canvasId?: string,
    options?: { minSeverity?: 'warning' | 'info'; rules?: string[]; ignoreNodeIds?: string[] }
  ): Record<string, unknown>
  createNodes(
    nodes: Array<Record<string, unknown>>,
    options?: { canvasId?: string; responseMode?: OpenPencilResponseMode; dryRun?: boolean }
  ): OpenPencilMutationBatchResult
  updateNodes(
    nodes: Array<Record<string, unknown>>,
    options?: { canvasId?: string; responseMode?: OpenPencilResponseMode; dryRun?: boolean }
  ): OpenPencilMutationBatchResult
  upsertNodes(
    nodes: Array<Record<string, unknown>>,
    options?: { canvasId?: string; responseMode?: OpenPencilResponseMode; dryRun?: boolean }
  ): OpenPencilMutationBatchResult
  reparentNodes(
    moves: Array<{
      id: string
      parentId?: string | null
      index?: number
      preserveWorldPosition?: boolean
    }>,
    options?: { canvasId?: string; responseMode?: OpenPencilResponseMode; dryRun?: boolean }
  ): OpenPencilMutationBatchResult
  duplicateNode(
    nodeId: string,
    offsetX: number,
    offsetY: number,
    options?: {
      parentId?: string
      count?: number
      canvasId?: string
      newName?: string
      keepNames?: string[]
      excludeNames?: string[]
      responseMode?: OpenPencilResponseMode
      dryRun?: boolean
    }
  ): {
    dryRun: boolean
    createdCount: number
    prunedCount: number
    nodes: OpenPencilNodeSummaryItem[] | OpenPencilNodeReceipt[]
  }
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
      responseMode?: OpenPencilResponseMode
    },
    canvasId?: string
  ): OpenPencilNodeSummaryItem[] | OpenPencilNodeReceipt[]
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
  searchIcons(options?: {
    queries?: string[]
    prefix?: string
    category?: string
    limit?: number
    offlineOnly?: boolean
  }): Promise<{
    bundledSets: Array<{
      prefix: string
      name: string
      total: number
      offline: true
      categories: string[]
    }>
    note?: string
    results: Record<string, { icons: string[]; total: number }>
  }>
  insertIcons(
    items: Array<{
      icon: string
      tempId?: string
      name?: string
      parentId?: string
      index?: number
      replaceNodeId?: string
      x?: number
      y?: number
      size?: number
      color?: string
      layoutAlignSelf?: OpenPencilLayoutAlignSelf
    }>,
    options?: { canvasId?: string; responseMode?: OpenPencilResponseMode; dryRun?: boolean }
  ): Promise<{
    dryRun: boolean
    insertedCount: number
    updatedCount: number
    notFound: string[]
    idMap?: Record<string, string>
    warnings: string[]
    nodes: OpenPencilNodeSummaryItem[] | OpenPencilNodeReceipt[]
  }>
  exportSvg(canvasId?: string, nodeId?: string): string
  exportPng(canvasId?: string, nodeId?: string, scale?: number): Promise<string>
}

export interface OpenPencilPluginConfig extends Record<string, unknown> {
  defaultExportFormat?: 'svg' | 'png'
  exportScale?: number
}

function requireBridge(context: ToolContext): OpenPencilBridge {
  const bridge = context.getCapability<OpenPencilBridge>(OPENPENCIL_BRIDGE_CAPABILITY_ID)
  if (!bridge) {
    throw new Error('OpenPencil 画布能力尚未就绪（微应用未打开或已被禁用），请先打开一次「OpenPencil 画布」微应用。')
  }
  return bridge
}

const responseModeSchema = z
  .enum(['summary', 'full'])
  .optional()
  .describe(
    'Receipt verbosity: "summary" (default, compact ids + bounds + warnings to save tokens) or "full" (complete snapshots).'
  )

const dryRunSchema = z
  .boolean()
  .optional()
  .describe(
    'Layout rehearsal mode: when true, runs layout & validation and returns computed worldX/worldY/warnings, then atomically rolls back without modifying the canvas.'
  )

const typographyAndLayoutFields = {
  clipsContent: z.boolean().optional(),
  fontWeight: z
    .number()
    .int()
    .min(100)
    .max(900)
    .optional()
    .describe('Font weight (400 regular, 500 medium, 600 semibold, 700 bold).'),
  fontFamily: z.string().trim().min(1).optional(),
  italic: z.boolean().optional(),
  textAlign: z
    .enum(['LEFT', 'CENTER', 'RIGHT', 'JUSTIFIED'])
    .optional()
    .describe('Horizontal text alignment inside the text box (use "RIGHT" for numeric columns instead of manual x math).'),
  verticalAlign: z.enum(['TOP', 'CENTER', 'BOTTOM']).optional(),
  textAutoResize: z
    .enum(['NONE', 'HEIGHT', 'WIDTH_AND_HEIGHT'])
    .optional()
    .describe('Auto-resize text box to fit content ("WIDTH_AND_HEIGHT" for single-line labels, "HEIGHT" for fixed-width paragraphs).'),
  maxLines: z.number().int().min(1).nullable().optional(),
  layoutMode: z.enum(['NONE', 'HORIZONTAL', 'VERTICAL']).nullable().optional(),
  layoutPositioning: z.enum(['AUTO', 'ABSOLUTE']).optional(),
  layoutGrow: z
    .number()
    .min(0)
    .optional()
    .describe('Flex grow factor inside an Auto Layout parent (1 = fill remaining primary-axis space, 0 = fixed).'),
  layoutAlignSelf: z
    .enum(['AUTO', 'MIN', 'CENTER', 'MAX', 'STRETCH', 'BASELINE'])
    .optional()
    .describe('Cross-axis self alignment inside an Auto Layout parent ("STRETCH" fills cross axis).'),
  widthSizing: z
    .enum(['FIXED', 'HUG', 'FILL'])
    .optional()
    .describe('Figma standard horizontal sizing: "HUG" wraps content, "FILL" stretches inside Auto Layout parent, "FIXED" keeps explicit width.'),
  heightSizing: z
    .enum(['FIXED', 'HUG', 'FILL'])
    .optional()
    .describe('Figma standard vertical sizing: "HUG" wraps content, "FILL" stretches inside Auto Layout parent, "FIXED" keeps explicit height.'),
  horizontalConstraint: z.enum(['MIN', 'CENTER', 'MAX', 'STRETCH', 'SCALE']).optional(),
  verticalConstraint: z.enum(['MIN', 'CENTER', 'MAX', 'STRETCH', 'SCALE']).optional(),
  primaryAxisAlign: z.enum(['MIN', 'CENTER', 'MAX', 'SPACE_BETWEEN']).optional(),
  counterAxisAlign: z.enum(['MIN', 'CENTER', 'MAX', 'STRETCH']).optional(),
}

const createNodeSchema = z.object({
  tempId: z
    .string()
    .trim()
    .min(1)
    .optional()
    .describe('Temporary intra-batch alias so child nodes in the same call can reference parentId; mapped to real ID in idMap.'),
  id: z.string().trim().min(1).optional(),
  parentId: z.string().trim().min(1).optional(),
  coordinateSpace: z.enum(['local', 'absolute']).optional(),
  type: z.enum(['frame', 'rect', 'ellipse', 'text', 'path']),
  name: z.string().trim().min(1).optional(),
  x: z.number().optional().describe('Local X (defaults to 0, auto-reflowed inside Auto Layout parents).'),
  y: z.number().optional().describe('Local Y (defaults to 0, auto-reflowed inside Auto Layout parents).'),
  width: z.number().positive().optional(),
  height: z.number().positive().optional(),
  fill: z.string().optional(),
  stroke: z.string().optional(),
  strokeWidth: z.number().min(0).optional(),
  strokeAlign: z.enum(['INSIDE', 'CENTER', 'OUTSIDE']).optional(),
  radius: z.number().min(0).optional(),
  opacity: z.number().min(0).max(1).optional(),
  text: z.string().optional(),
  fontSize: z.number().positive().optional(),
  lineHeight: z.number().positive().optional().describe('Line height in px.'),
  letterSpacing: z.number().optional().describe('Letter spacing in px.'),
  pathData: z.string().optional(),
  viewBox: z.string().optional(),
  itemSpacing: z.number().min(0).optional(),
  padding: z.number().min(0).optional(),
  paddingTop: z.number().min(0).optional(),
  paddingRight: z.number().min(0).optional(),
  paddingBottom: z.number().min(0).optional(),
  paddingLeft: z.number().min(0).optional(),
  ...typographyAndLayoutFields,
})

const patchNodeSchema = z.object({
  id: z
    .string()
    .trim()
    .min(1)
    .describe('Real persisted node ID to patch. Throws node_not_found if missing (never silently creates duplicates).'),
  parentId: z.string().trim().min(1).nullable().optional().describe('Move to a new parent ID, or pass null to move to top-level page.'),
  coordinateSpace: z.enum(['local', 'absolute']).optional(),
  name: z.string().trim().min(1).optional(),
  x: z.number().optional(),
  y: z.number().optional(),
  width: z.number().positive().optional(),
  height: z.number().positive().optional(),
  fill: z.string().nullable().optional().describe('Pass null or "none" to clear fill; omit to leave unchanged.'),
  stroke: z.string().nullable().optional().describe('Pass null or "none" to clear stroke; omit to leave unchanged.'),
  strokeWidth: z.number().min(0).nullable().optional(),
  strokeAlign: z.enum(['INSIDE', 'CENTER', 'OUTSIDE']).optional(),
  radius: z.number().min(0).nullable().optional(),
  opacity: z.number().min(0).max(1).nullable().optional(),
  text: z.string().nullable().optional(),
  fontSize: z.number().positive().optional(),
  lineHeight: z.number().positive().nullable().optional().describe('Line height in px, or null to reset to automatic.'),
  letterSpacing: z.number().nullable().optional(),
  pathData: z.string().optional(),
  viewBox: z.string().optional(),
  itemSpacing: z.number().min(0).nullable().optional(),
  padding: z.number().min(0).nullable().optional(),
  paddingTop: z.number().min(0).nullable().optional(),
  paddingRight: z.number().min(0).nullable().optional(),
  paddingBottom: z.number().min(0).nullable().optional(),
  paddingLeft: z.number().min(0).nullable().optional(),
  ...typographyAndLayoutFields,
})

const upsertNodeSchema = patchNodeSchema.extend({
  id: z.string().trim().min(1).optional(),
  tempId: z.string().trim().min(1).optional(),
  type: z.enum(['frame', 'rect', 'ellipse', 'text', 'path']).optional(),
})

export const pencilListCanvasesTool = defineTool<Record<string, never>, OpenPencilPluginConfig>({
  name: 'pencil_list_canvases',
  appIds: ['remote-design', 'remote-agent'],
  description:
    'List all local OpenPencil canvas instances AND all pages inside the active canvas (with active state and node counts).',
  parameters: z.object({}).strict(),
  execute(_args, context) {
    context.logger.info('Listing OpenPencil canvases and pages')
    const canvases = requireBridge(context).listCanvases()
    return JSON.stringify({ count: canvases.length, canvases })
  },
})

export const pencilQueryNodesTool = defineTool({
  name: 'pencil_query_nodes',
  appIds: ['remote-design', 'remote-agent'],
  description:
    'Fast filtered & field-projected node query. Use this instead of pencil_inspect_canvas or pencil_get_design_bundle when searching by ancestorId, node type, name/text pattern, or reading specific fields without truncation.',
  parameters: z
    .object({
      canvasId: z.string().optional(),
      filter: z
        .object({
          ancestorId: z.string().trim().min(1).optional().describe('Only match descendants inside this frame/component ID.'),
          types: z
            .array(z.enum(['frame', 'rect', 'ellipse', 'text', 'path', 'component', 'instance']))
            .optional(),
          namePattern: z.string().optional().describe('Case-insensitive regex or substring match on layer name.'),
          textPattern: z.string().optional().describe('Case-insensitive regex or substring match on text content.'),
        })
        .strict()
        .optional(),
      fields: z
        .array(z.string().min(1))
        .optional()
        .describe(
          'Fields to project (default: id,parentId,type,name,x,y,width,height,text). Also supports worldX,worldY,fill,stroke,fontSize,fontWeight,textAlign,widthSizing,heightSizing,layoutMode,childIds.'
        ),
      limit: z.number().int().min(1).max(500).optional().describe('Max nodes to return (default 100).'),
    })
    .strict(),
  execute(args, context) {
    return JSON.stringify(requireBridge(context).queryNodes(args))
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
  async execute(args, context) {
    return JSON.stringify(await requireBridge(context).createPage(args.name, args.switchTo ?? true))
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
  async execute(args, context) {
    return JSON.stringify(await requireBridge(context).switchTarget(args))
  },
})

export const pencilInspectCanvasTool = defineTool({
  name: 'pencil_inspect_canvas',
  appIds: ['remote-design', 'remote-agent'],
  description:
    'Inspect pages, content bounds, current selection, and top-level/full node list. For canvases with 50+ nodes, prefer pencil_query_nodes with filter & fields to avoid output truncation.',
  parameters: z
    .object({
      canvasId: z.string().optional().describe('Optional active canvas ID.'),
    })
    .strict(),
  execute(args, context) {
    const detail = requireBridge(context).inspectCanvas(args.canvasId)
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
    'One-shot design handoff tool: returns the hierarchical nested node tree (auto-folds deep leaves on 120+ node multi-screen canvases so all top-level frames are returned intact without truncation), live semantic tokens, optional SVG markup, and optional PNG preview.',
  parameters: z
    .object({
      canvasId: z.string().optional(),
      nodeId: z.string().optional().describe('Optional target frame/card ID to inspect its full subtree.'),
      includeSvg: z
        .boolean()
        .optional()
        .describe('Include SVG markup (auto-enabled for <=80 nodes, auto-omitted for large multi-frame canvases unless explicitly true).'),
      includePreview: z.boolean().optional(),
      maxDepth: z
        .number()
        .int()
        .min(1)
        .max(12)
        .optional()
        .describe('Optional tree depth limit (auto-adaptive on 120+ node canvases).'),
    })
    .strict(),
  async execute(args, context) {
    const bridge = requireBridge(context)
    const bundle = bridge.getDesignBundle({
      canvasId: args.canvasId,
      nodeId: args.nodeId,
      includeSvg: args.includeSvg,
      maxDepth: args.maxDepth,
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
        // 预览失败不影响结构返回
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
    'Read exact post-layout persisted state for one or more known node IDs (local x/y, worldX/worldY, width/height, typography, sizing, childIds).',
  parameters: z
    .object({
      canvasId: z.string().optional().describe('Optional active canvas ID.'),
      nodeIds: z.array(z.string().min(1)).min(1).describe('Node IDs to inspect.'),
    })
    .strict(),
  execute(args, context) {
    return JSON.stringify(requireBridge(context).getNodes(args.nodeIds, args.canvasId))
  },
})

export const pencilMeasureTextTool = defineTool({
  name: 'pencil_measure_text',
  description:
    'Measure rendered pixel width, height, and lineCount of a single text string. When measuring multiple strings, use pencil_measure_texts instead.',
  parameters: z
    .object({
      text: z.string().describe('Text string to measure.'),
      fontSize: z.number().positive().describe('Font size in px.'),
      fontWeight: z.number().int().min(100).max(900).optional(),
      lineHeight: z.number().positive().optional(),
      maxWidth: z.number().positive().optional().describe('Optional max width for wrapping.'),
    })
    .strict(),
  execute(args, context) {
    return JSON.stringify(
      requireBridge(context).measureText(
        args.text,
        args.fontSize,
        args.maxWidth,
        args.fontWeight,
        args.lineHeight
      )
    )
  },
})

export const pencilMeasureTextsTool = defineTool({
  name: 'pencil_measure_texts',
  description:
    'Batch measure exact pixel width, height, and lineCount for multiple text strings in a single tool call. Note: for right/center-aligned columns or hug-content labels, prefer native textAlign="RIGHT" and widthSizing="HUG" instead of manual coordinate measurement.',
  parameters: z
    .object({
      items: z
        .array(
          z
            .object({
              key: z.string().optional().describe('Optional caller label echoed back in result.'),
              text: z.string(),
              fontSize: z.number().positive(),
              fontWeight: z.number().int().min(100).max(900).optional(),
              lineHeight: z.number().positive().optional(),
              maxWidth: z.number().positive().optional(),
            })
            .strict()
        )
        .min(1)
        .max(200),
    })
    .strict(),
  execute(args, context) {
    return JSON.stringify({ results: requireBridge(context).measureTexts(args.items) })
  },
})

export const pencilGetTokensTool = defineTool({
  name: 'pencil_get_tokens',
  appIds: ['remote-design', 'remote-agent'],
  description:
    'Get the live semantic design tokens ($bg, $surface, $border, $primary, $foreground, etc.) along with theme mode.',
  parameters: z.object({}).strict(),
  execute(_args, context) {
    return JSON.stringify(requireBridge(context).getTokens())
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
    return JSON.stringify(getPluginStyleGuide(args.styleKey, args.forceReload))
  },
})

export const pencilCreateNodesTool = defineTool({
  name: 'pencil_create_nodes',
  description:
    'Atomically create new frames, shapes, text layers (with native textAlign/fontWeight/lineHeight/widthSizing), or SVG paths. Supports tempId -> parentId chaining within the same batch, dryRun layout rehearsal, and whole-batch rollback on error.',
  parameters: z
    .object({
      canvasId: z.string().optional(),
      responseMode: responseModeSchema,
      dryRun: dryRunSchema,
      nodes: z.array(createNodeSchema).min(1),
    })
    .strict(),
  execute(args, context) {
    return JSON.stringify(
      requireBridge(context).createNodes(args.nodes, {
        canvasId: args.canvasId,
        responseMode: args.responseMode,
        dryRun: args.dryRun,
      })
    )
  },
})

export const pencilUpdateNodesTool = defineTool({
  name: 'pencil_update_nodes',
  description:
    'Atomically PATCH existing nodes by real ID. Only id is required: omitted fields stay unchanged, null clears optional properties (fill, stroke, radius, lineHeight, layoutMode, padding), and unknown IDs throw node_not_found instead of creating duplicate nodes.',
  parameters: z
    .object({
      canvasId: z.string().optional(),
      responseMode: responseModeSchema,
      dryRun: dryRunSchema,
      nodes: z.array(patchNodeSchema).min(1),
    })
    .strict(),
  execute(args, context) {
    return JSON.stringify(
      requireBridge(context).updateNodes(args.nodes, {
        canvasId: args.canvasId,
        responseMode: args.responseMode,
        dryRun: args.dryRun,
      })
    )
  },
})

export const pencilUpsertNodesTool = defineTool({
  name: 'pencil_upsert_nodes',
  description:
    'Atomically create or PATCH nodes on an OpenPencil canvas. Defaults to compact responseMode="summary" ({id, action, worldX, worldY, width, height, warnings}) and supports dryRun=true layout rehearsal. Prefer pencil_create_nodes / pencil_update_nodes for explicit create vs patch separation.',
  parameters: z
    .object({
      canvasId: z.string().optional().describe('Optional active canvas ID.'),
      responseMode: responseModeSchema,
      dryRun: dryRunSchema,
      nodes: z.array(upsertNodeSchema).min(1).describe('Nodes to create or patch.'),
    })
    .strict(),
  execute(args, context) {
    return JSON.stringify(
      requireBridge(context).upsertNodes(args.nodes, {
        canvasId: args.canvasId,
        responseMode: args.responseMode,
        dryRun: args.dryRun,
      })
    )
  },
})

export const pencilReparentNodesTool = defineTool({
  name: 'pencil_reparent_nodes',
  description:
    'Atomically move existing nodes into a new parent container (or top-level page when parentId is null) and optionally set child z-order/Auto Layout index without recreating nodes.',
  parameters: z
    .object({
      canvasId: z.string().optional(),
      responseMode: responseModeSchema,
      dryRun: dryRunSchema,
      moves: z
        .array(
          z
            .object({
              id: z.string().trim().min(1),
              parentId: z.string().trim().min(1).nullable().optional(),
              index: z.number().int().min(0).optional().describe('Optional 0-based child index inside target parent.'),
              preserveWorldPosition: z
                .boolean()
                .optional()
                .describe('Preserve visual worldX/worldY coordinates when moving across non-Auto-Layout containers (default true).'),
            })
            .strict()
        )
        .min(1),
    })
    .strict(),
  execute(args, context) {
    return JSON.stringify(
      requireBridge(context).reparentNodes(args.moves, {
        canvasId: args.canvasId,
        responseMode: args.responseMode,
        dryRun: args.dryRun,
      })
    )
  },
})

export const pencilDuplicateNodeTool = defineTool({
  name: 'pencil_duplicate_node',
  description:
    'Deep-clone an existing node/frame with optional selective subtree pruning (keepNames / excludeNames) so you can reuse a page shell (e.g. keepNames: ["Sidebar", "Topbar"]) without cloning and deleting unwanted content trees.',
  parameters: z
    .object({
      canvasId: z.string().optional(),
      nodeId: z.string().trim().min(1),
      offsetX: z.number(),
      offsetY: z.number(),
      parentId: z.string().trim().min(1).optional(),
      count: z.number().int().min(1).max(20).optional(),
      newName: z.string().trim().min(1).optional().describe('Optional new name for the cloned root.'),
      keepNames: z
        .array(z.string().min(1))
        .optional()
        .describe('If set, only direct children matching these names/wildcards are kept; all other direct child subtrees are pruned.'),
      excludeNames: z
        .array(z.string().min(1))
        .optional()
        .describe('Recursively prune any descendant subtrees matching these names/wildcards.'),
      responseMode: responseModeSchema,
      dryRun: dryRunSchema,
    })
    .strict(),
  execute(args, context) {
    return JSON.stringify(
      requireBridge(context).duplicateNode(args.nodeId, args.offsetX, args.offsetY, {
        parentId: args.parentId,
        count: args.count,
        canvasId: args.canvasId,
        newName: args.newName,
        keepNames: args.keepNames,
        excludeNames: args.excludeNames,
        responseMode: args.responseMode,
        dryRun: args.dryRun,
      })
    )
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
      responseMode: responseModeSchema,
    })
    .strict(),
  execute(args, context) {
    const arranged = requireBridge(context).arrangeGrid(
      args.nodeIds,
      {
        columns: args.columns,
        gapX: args.gapX,
        gapY: args.gapY,
        originX: args.originX,
        originY: args.originY,
        cellW: args.cellW,
        cellH: args.cellH,
        responseMode: args.responseMode,
      },
      args.canvasId
    )
    return JSON.stringify({ arrangedCount: arranged.length, nodes: arranged })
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
  execute(args, context) {
    return JSON.stringify(requireBridge(context).createComponent(args.nodeId, args.name, args.canvasId))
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
  execute(args, context) {
    return JSON.stringify(
      requireBridge(context).instantiateComponent(args.componentId, args.x, args.y, {
        parentId: args.parentId,
        canvasId: args.canvasId,
      })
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
  execute(args, context) {
    return JSON.stringify(requireBridge(context).deleteNodes(args.nodeIds, args.canvasId))
  },
})

export const pencilCheckLayoutTool = defineTool({
  name: 'pencil_check_layout',
  description:
    'Audit the current OpenPencil canvas for layout issues (automatically exempts chart VECTOR path overlays). Supports minSeverity, rules, ignoreNodeIds, and returns actionable fix suggestions.',
  parameters: z
    .object({
      canvasId: z.string().optional(),
      minSeverity: z.enum(['warning', 'info']).optional(),
      rules: z.array(z.string().min(1)).optional(),
      ignoreNodeIds: z
        .array(z.string().min(1))
        .optional()
        .describe('Optional node IDs to exclude from audit checks (e.g. intentional decorative overlaps).'),
    })
    .strict(),
  execute(args, context) {
    return JSON.stringify(
      requireBridge(context).checkLayout(args.canvasId, {
        minSeverity: args.minSeverity,
        rules: args.rules,
        ignoreNodeIds: args.ignoreNodeIds,
      })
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
  async execute(args, context) {
    const scale = args.scale ?? 1.5
    const dataUrl = await requireBridge(context).exportPng(args.canvasId, args.nodeId, scale)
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

export const pencilSearchIconsTool = defineTool({
  name: 'pencil_search_icons',
  appIds: ['remote-design', 'remote-agent'],
  description:
    'Search or browse crisp 24px vector icons from OpenPencil\'s built-in offline @iconify-json/guidance pack (360 icons across 21 categories: UI, Arrows, Security, Work, Money, Services, Objects, Places, Transportation, Accessibility, Health, etc.) and the Iconify ecosystem (lucide, tabler, mdi, solar). Pass multiple queries in one call to search in parallel.',
  parameters: z
    .object({
      queries: z
        .array(z.string().min(1))
        .min(1)
        .max(20)
        .optional()
        .describe(
          'English search keywords searched in parallel (e.g. ["bell", "arrow right", "user", "settings"]). Omit to browse the built-in offline guidance set.'
        ),
      prefix: z
        .string()
        .trim()
        .min(1)
        .optional()
        .describe(
          'Optional Iconify set prefix: "guidance" (built-in offline, 0ms, always available), "lucide", "tabler", "mdi", "solar", etc.'
        ),
      category: z
        .string()
        .trim()
        .min(1)
        .optional()
        .describe(
          'Optional category filter for built-in guidance set (e.g. "UI", "Arrows", "Security", "Work", "Money", "Services", "Objects", "Places").'
        ),
      limit: z
        .number()
        .int()
        .min(1)
        .max(100)
        .optional()
        .describe('Max icons per query (default 16).'),
      offlineOnly: z
        .boolean()
        .optional()
        .describe('When true, only search the built-in offline guidance icon set.'),
    })
    .strict(),
  async execute(args, context) {
    return JSON.stringify(await requireBridge(context).searchIcons(args))
  },
})

export const pencilInsertIconsTool = defineTool({
  name: 'pencil_insert_icons',
  description:
    'Batch insert or swap/recolor real Iconify vector icons (built-in offline "guidance:<name>" or online "lucide:<name>", "tabler:<name>", etc.) into any Frame / Auto Layout container on the canvas. Always prefer this over hand-drawing crude geometric circles/paths for UI icons.',
  parameters: z
    .object({
      canvasId: z.string().optional(),
      responseMode: responseModeSchema,
      dryRun: dryRunSchema,
      icons: z
        .array(
          z
            .object({
              icon: z
                .string()
                .trim()
                .min(1)
                .describe(
                  'Icon identifier in "prefix:name" format (e.g. "guidance:alarm-bell", "guidance:up-arrow", "lucide:search"). If prefix is omitted, matches built-in "guidance:<name>".'
                ),
              tempId: z
                .string()
                .trim()
                .min(1)
                .optional()
                .describe('Optional caller alias echoed back in idMap.'),
              name: z
                .string()
                .trim()
                .min(1)
                .optional()
                .describe('Optional layer name override.'),
              parentId: z
                .string()
                .trim()
                .min(1)
                .optional()
                .describe('Parent Frame / Auto Layout container ID (omit for top-level page).'),
              index: z
                .number()
                .int()
                .min(0)
                .optional()
                .describe('Optional 0-based child order inside parent Auto Layout container.'),
              replaceNodeId: z
                .string()
                .trim()
                .min(1)
                .optional()
                .describe('Optional existing icon frame ID to swap glyph and/or recolor in place.'),
              x: z.number().optional(),
              y: z.number().optional(),
              size: z
                .number()
                .positive()
                .optional()
                .describe('Square icon size in px (default 24, e.g. 16, 20, 24, 32).'),
              color: z
                .string()
                .trim()
                .min(1)
                .optional()
                .describe(
                  'Icon tint color: semantic token ("$primary", "$foreground", "$muted-foreground", "$primary-foreground", "$destructive") or "#RRGGBB" (default "$foreground").'
                ),
              layoutAlignSelf: z
                .enum(['AUTO', 'MIN', 'CENTER', 'MAX', 'STRETCH', 'BASELINE'])
                .optional(),
            })
            .strict()
        )
        .min(1)
        .max(100),
    })
    .strict(),
  async execute(args, context) {
    return JSON.stringify(
      await requireBridge(context).insertIcons(args.icons, {
        canvasId: args.canvasId,
        responseMode: args.responseMode,
        dryRun: args.dryRun,
      })
    )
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
    const bridge = requireBridge(context)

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

const pencilCreateKnowledgeMapTool = defineTool({
  name: 'pencil_create_knowledge_map',
  description:
    'Create a new OpenPencil canvas (by default) and render a structured knowledge graph with deterministic topological layout, mastery status cards (mastered / in_progress / not_started / skipped), and dependency arrows. Ideal for Study mode or architecture visualization.',
  platforms: ['desktop', 'browser'],
  appIds: ['remote-agent', 'remote-design'],
  parameters: z.object({
    title: z.string().min(1).describe('Title of the knowledge map / study objective'),
    summary: z.string().optional().describe('Optional subtitle or learning route overview'),
    createNewCanvas: z
      .boolean()
      .optional()
      .default(true)
      .describe('Create and switch to a brand-new OpenPencil canvas before drawing (default true)'),
    canvasId: z
      .string()
      .optional()
      .describe('Target existing canvas ID when createNewCanvas is false'),
    nodes: z
      .array(
        z.object({
          id: z.string().min(1),
          label: z.string().min(1),
          summary: z.string().optional(),
          status: z.enum(['mastered', 'in_progress', 'not_started', 'skipped']).optional(),
        })
      )
      .min(1)
      .describe('Ordered knowledge concept nodes'),
    edges: z
      .array(
        z.object({
          from: z.string().min(1),
          to: z.string().min(1),
          label: z.string().optional(),
        })
      )
      .default([])
      .describe('Directed dependency / call-chain edges between node IDs'),
  }),
  async execute(args, context) {
    const bridge = requireBridge(context)
    let targetCanvasId = args.canvasId
    let targetCanvasName = args.title

    if (args.createNewCanvas !== false) {
      const created = await bridge.createCanvas(`知识图谱 · ${args.title}`)
      targetCanvasId = created.id
      targetCanvasName = created.name
    }

    const payloadNodes = buildKnowledgeMapNodes({
      title: args.title,
      summary: args.summary,
      nodes: args.nodes,
      edges: args.edges,
    })

    const receipt = bridge.createNodes(payloadNodes, {
      canvasId: targetCanvasId,
      responseMode: 'summary',
    })

    return JSON.stringify({
      canvasId: targetCanvasId,
      canvasName: targetCanvasName,
      rootFrameId: receipt.idMap?.km_root ?? null,
      createdNodes: receipt.createdCount,
      conceptCount: args.nodes.length,
      edgeCount: args.edges.length,
      warnings: receipt.warnings,
    })
  },
})

export const openPencilPlugin = definePlugin<OpenPencilPluginConfig>({
  manifest: {
    id: 'com.kiriyama.openpencil-studio',
    name: 'OpenPencil Design Tools',
    version: '1.7.0',
    description:
      'Atomic vector design, bundled offline Iconify (Guidance) + online icon search & batch placement, Study knowledge-map canvas generator, PATCH updates, filtered node queries, native typography, Auto Layout HUG/FILL sizing, selective subtree cloning, layout auditing, PNG/SVG export, and Agent canvas picker Vue SFC extension.',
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
    pencilQueryNodesTool,
    pencilCreatePageTool,
    pencilSwitchPageTool,
    pencilInspectCanvasTool,
    pencilGetDesignBundleTool,
    pencilGetNodeTool,
    pencilMeasureTextTool,
    pencilMeasureTextsTool,
    pencilGetTokensTool,
    pencilGetStyleGuideTool,
    pencilCreateNodesTool,
    pencilUpdateNodesTool,
    pencilUpsertNodesTool,
    pencilReparentNodesTool,
    pencilDuplicateNodeTool,
    pencilArrangeGridTool,
    pencilCreateComponentTool,
    pencilInstantiateComponentTool,
    pencilDeleteNodesTool,
    pencilSearchIconsTool,
    pencilInsertIconsTool,
    pencilCheckLayoutTool,
    pencilRenderPreviewTool,
    pencilExportAssetTool,
    pencilCreateKnowledgeMapTool,
  ],
  uiExtensions: [openpencilAgentCanvasPickerExtension, openpencilStudyKnowledgeMapExtension],
})

export default openPencilPlugin
