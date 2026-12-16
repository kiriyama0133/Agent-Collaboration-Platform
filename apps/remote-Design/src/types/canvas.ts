export const OPENPENCIL_BRIDGE_KEY = Symbol.for('@agent/openpencil/bridge')

export type DesignNodeType = 'frame' | 'rect' | 'ellipse' | 'text' | 'path'
export type DesignQueryNodeType = DesignNodeType | 'component' | 'instance'
export type DesignLayoutMode = 'NONE' | 'HORIZONTAL' | 'VERTICAL' | 'GRID'
export type DesignAxisAlign = 'MIN' | 'CENTER' | 'MAX' | 'SPACE_BETWEEN'
export type DesignCounterAxisAlign = 'MIN' | 'CENTER' | 'MAX' | 'STRETCH'
export type DesignCoordinateSpace = 'local' | 'absolute'
export type DesignStrokeAlign = 'INSIDE' | 'CENTER' | 'OUTSIDE'
export type DesignLayoutPositioning = 'AUTO' | 'ABSOLUTE'
export type DesignTextAlign = 'LEFT' | 'CENTER' | 'RIGHT' | 'JUSTIFIED'
export type DesignTextVerticalAlign = 'TOP' | 'CENTER' | 'BOTTOM'
export type DesignTextAutoResize = 'NONE' | 'HEIGHT' | 'WIDTH_AND_HEIGHT'
export type DesignLayoutSizing = 'FIXED' | 'HUG' | 'FILL'
export type DesignLayoutAlignSelf = 'AUTO' | 'MIN' | 'CENTER' | 'MAX' | 'STRETCH' | 'BASELINE'
export type DesignConstraintType = 'MIN' | 'CENTER' | 'MAX' | 'STRETCH' | 'SCALE'
export type DesignResponseMode = 'summary' | 'full'

export interface DesignNode {
  id: string
  parentId?: string
  type: DesignNodeType
  name: string
  x: number
  y: number
  width: number
  height: number
  fill?: string
  stroke?: string
  strokeWidth?: number
  strokeAlign?: DesignStrokeAlign
  radius?: number
  opacity?: number
  clipsContent?: boolean
  text?: string
  fontSize?: number
  fontWeight?: number
  fontFamily?: string
  italic?: boolean
  textAlign?: DesignTextAlign
  verticalAlign?: DesignTextVerticalAlign
  textAutoResize?: DesignTextAutoResize
  lineHeight?: number
  letterSpacing?: number
  maxLines?: number
  pathData?: string
  viewBox?: string
  layoutMode?: DesignLayoutMode
  layoutPositioning?: DesignLayoutPositioning
  layoutGrow?: number
  layoutAlignSelf?: DesignLayoutAlignSelf
  widthSizing?: DesignLayoutSizing
  heightSizing?: DesignLayoutSizing
  horizontalConstraint?: DesignConstraintType
  verticalConstraint?: DesignConstraintType
  itemSpacing?: number
  padding?: number
  paddingTop?: number
  paddingRight?: number
  paddingBottom?: number
  paddingLeft?: number
  primaryAxisAlign?: DesignAxisAlign
  counterAxisAlign?: DesignCounterAxisAlign
}

export interface DesignNodeCreateInput extends Omit<DesignNode, 'id' | 'name' | 'x' | 'y' | 'width' | 'height'> {
  /** 同批次内供子节点 parentId 引用的临时别名（如 "card-1"），回执中会映射为真实节点 id */
  tempId?: string
  /** 兼容旧版调用方在创建时传入 id 作为临时别名 */
  id?: string
  name?: string
  x?: number
  y?: number
  width?: number
  height?: number
  coordinateSpace?: DesignCoordinateSpace
}

/** PATCH 更新输入：仅 id 必填；省略字段保持原值不变；显式传 null 清除对应可选属性 */
export interface DesignNodePatchInput {
  id: string
  parentId?: string | null
  coordinateSpace?: DesignCoordinateSpace
  name?: string
  x?: number
  y?: number
  width?: number
  height?: number
  fill?: string | null
  stroke?: string | null
  strokeWidth?: number | null
  strokeAlign?: DesignStrokeAlign
  radius?: number | null
  opacity?: number | null
  clipsContent?: boolean
  text?: string | null
  fontSize?: number
  fontWeight?: number
  fontFamily?: string
  italic?: boolean
  textAlign?: DesignTextAlign
  verticalAlign?: DesignTextVerticalAlign
  textAutoResize?: DesignTextAutoResize
  lineHeight?: number | null
  letterSpacing?: number | null
  maxLines?: number | null
  pathData?: string
  viewBox?: string
  layoutMode?: DesignLayoutMode | null
  layoutPositioning?: DesignLayoutPositioning
  layoutGrow?: number
  layoutAlignSelf?: DesignLayoutAlignSelf
  widthSizing?: DesignLayoutSizing
  heightSizing?: DesignLayoutSizing
  horizontalConstraint?: DesignConstraintType
  verticalConstraint?: DesignConstraintType
  itemSpacing?: number | null
  padding?: number | null
  paddingTop?: number | null
  paddingRight?: number | null
  paddingBottom?: number | null
  paddingLeft?: number | null
  primaryAxisAlign?: DesignAxisAlign
  counterAxisAlign?: DesignCounterAxisAlign
}

export interface DesignNodeUpsertInput extends Omit<DesignNodePatchInput, 'id'> {
  id?: string
  tempId?: string
  type?: DesignNodeType
}

/** 写操作或单节点读取后的完整落盘快照 */
export interface DesignNodeReceipt extends DesignNode {
  action?: 'created' | 'updated' | 'cloned' | 'reparented'
  tempId?: string
  worldX: number
  worldY: number
  childIds?: string[]
  vectorVertexCount?: number
  warnings?: string[]
}

/** 默认 summary 轻量回执：仅保留 id / action / 真实几何边界与告警，大幅节省多轮历史 Token */
export interface DesignNodeSummaryItem {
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

export interface DesignMutationBatchResult {
  dryRun: boolean
  createdCount: number
  updatedCount: number
  idMap?: Record<string, string>
  warnings: string[]
  nodes: DesignNodeSummaryItem[] | DesignNodeReceipt[]
}

export interface DesignMutationOptions {
  canvasId?: string
  responseMode?: DesignResponseMode
  dryRun?: boolean
}

export interface QueryNodesFilter {
  ancestorId?: string
  types?: DesignQueryNodeType[]
  namePattern?: string
  textPattern?: string
}

export interface QueryNodesOptions {
  canvasId?: string
  filter?: QueryNodesFilter
  fields?: string[]
  limit?: number
}

export interface QueryNodesResult {
  totalMatched: number
  returnedCount: number
  truncated: boolean
  nodes: Array<Record<string, unknown>>
}

export interface ReparentMoveInput {
  id: string
  /** 传 null 或省略表示移至当前 Page 顶层 */
  parentId?: string | null
  index?: number
  preserveWorldPosition?: boolean
}

export interface DuplicateNodeOptions {
  parentId?: string
  count?: number
  canvasId?: string
  newName?: string
  /** 仅保留名称匹配的直接子图层（其余直接子树自动剔除） */
  keepNames?: string[]
  /** 递归剔除名称匹配的后代子树 */
  excludeNames?: string[]
  responseMode?: DesignResponseMode
  dryRun?: boolean
}

export interface DuplicateNodeResult {
  dryRun: boolean
  createdCount: number
  prunedCount: number
  nodes: DesignNodeSummaryItem[] | DesignNodeReceipt[]
}

export interface DeleteNodesSkippedItem {
  id: string
  reason: 'not_found' | 'deleted_with_parent'
}

export interface DeleteNodesReceipt {
  removedCount: number
  removedIds: string[]
  skipped: DeleteNodesSkippedItem[]
}

export interface TextMeasurementInput {
  key?: string
  text: string
  fontSize: number
  fontWeight?: number
  lineHeight?: number
  maxWidth?: number
}

export interface TextMeasurementResult {
  key?: string
  width: number
  height: number
  lineCount: number
  fontSize: number
}

export interface LayoutAuditOptions {
  minSeverity?: 'warning' | 'info'
  rules?: string[]
  ignoreNodeIds?: string[]
}

export interface LayoutAuditIssueDto {
  code: string
  severity: 'warning' | 'info'
  nodeId: string
  nodeName: string
  message: string
  suggestion?: string
}

export interface LayoutAuditReportDto {
  ok: boolean
  nodeCount: number
  issueCount: number
  issues: LayoutAuditIssueDto[]
}

export interface SemanticTokenPaletteDto {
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

export interface OpenPencilPageSummary {
  id: string
  name: string
  active: boolean
  nodeCount: number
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
  nodes: DesignNode[]
}

export interface ArrangeGridOptions {
  columns: number
  gapX: number
  gapY: number
  originX?: number
  originY?: number
  cellW?: number
  cellH?: number
  responseMode?: DesignResponseMode
}

export interface DesignBundleTreeNode {
  id: string
  type: DesignNodeType
  name: string
  x: number
  y: number
  width: number
  height: number
  fill?: string
  stroke?: string
  strokeWidth?: number
  strokeAlign?: DesignStrokeAlign
  radius?: number
  opacity?: number
  text?: string
  fontSize?: number
  fontWeight?: number
  textAlign?: DesignTextAlign
  layoutMode?: DesignLayoutMode
  itemSpacing?: number
  padding?: [number, number, number, number]
  folded?: boolean
  childCount?: number
  descendantCount?: number
  textPreview?: string[]
  children?: DesignBundleTreeNode[]
}

export interface DesignBundleResult {
  canvas: {
    id: string
    name: string
    activePageId: string
    activePageName: string
    contentBounds: { minX: number; minY: number; width: number; height: number }
  }
  theme: 'light' | 'dark'
  tokens: Record<string, string>
  nodeCount: number
  foldedDepth?: number
  note?: string
  tree: DesignBundleTreeNode[]
  svg?: string
}

export interface OpenPencilBridge {
  listCanvases(): OpenPencilCanvasSummary[]
  inspectCanvas(canvasId?: string): OpenPencilCanvasDetail | null
  queryNodes(options?: QueryNodesOptions): QueryNodesResult
  getDesignBundle(options?: {
    canvasId?: string
    nodeId?: string
    includeSvg?: boolean
    maxDepth?: number
  }): DesignBundleResult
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
  ): { nodes: DesignNodeReceipt[]; notFoundIds: string[] }
  getTokens(): SemanticTokenPaletteDto
  measureText(
    text: string,
    fontSize: number,
    maxWidth?: number,
    fontWeight?: number,
    lineHeight?: number
  ): TextMeasurementResult
  measureTexts(items: TextMeasurementInput[]): TextMeasurementResult[]
  checkLayout(canvasId?: string, options?: LayoutAuditOptions): LayoutAuditReportDto
  createNodes(
    nodes: DesignNodeCreateInput[],
    options?: DesignMutationOptions
  ): DesignMutationBatchResult
  updateNodes(
    nodes: DesignNodePatchInput[],
    options?: DesignMutationOptions
  ): DesignMutationBatchResult
  upsertNodes(
    nodes: DesignNodeUpsertInput[],
    options?: DesignMutationOptions | string
  ): DesignMutationBatchResult
  reparentNodes(
    moves: ReparentMoveInput[],
    options?: DesignMutationOptions
  ): DesignMutationBatchResult
  duplicateNode(
    nodeId: string,
    offsetX: number,
    offsetY: number,
    options?: DuplicateNodeOptions
  ): DuplicateNodeResult
  arrangeGrid(
    nodeIds: string[],
    options: ArrangeGridOptions,
    canvasId?: string
  ): DesignNodeSummaryItem[] | DesignNodeReceipt[]
  createComponent(nodeId: string, name?: string, canvasId?: string): DesignNodeReceipt
  instantiateComponent(
    componentId: string,
    x: number,
    y: number,
    options?: { parentId?: string; canvasId?: string }
  ): DesignNodeReceipt
  deleteNodes(nodeIds: string[], canvasId?: string): DeleteNodesReceipt
  exportSvg(canvasId?: string, nodeId?: string): string
  exportPng(canvasId?: string, nodeId?: string, scale?: number): Promise<string>
}
