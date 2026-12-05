export declare const OPENPENCIL_BRIDGE_KEY: unique symbol;
export type DesignNodeType = 'frame' | 'rect' | 'ellipse' | 'text' | 'path';
export type DesignLayoutMode = 'NONE' | 'HORIZONTAL' | 'VERTICAL' | 'GRID';
export type DesignAxisAlign = 'MIN' | 'CENTER' | 'MAX' | 'SPACE_BETWEEN';
export type DesignCoordinateSpace = 'local' | 'absolute';
export type DesignStrokeAlign = 'INSIDE' | 'CENTER' | 'OUTSIDE';
export type DesignLayoutPositioning = 'AUTO' | 'ABSOLUTE';
export interface DesignNode {
    id: string;
    parentId?: string;
    type: DesignNodeType;
    name: string;
    x: number;
    y: number;
    width: number;
    height: number;
    fill?: string;
    stroke?: string;
    strokeWidth?: number;
    strokeAlign?: DesignStrokeAlign;
    radius?: number;
    opacity?: number;
    text?: string;
    fontSize?: number;
    pathData?: string;
    viewBox?: string;
    layoutMode?: DesignLayoutMode;
    layoutPositioning?: DesignLayoutPositioning;
    itemSpacing?: number;
    padding?: number;
    paddingTop?: number;
    paddingRight?: number;
    paddingBottom?: number;
    paddingLeft?: number;
    primaryAxisAlign?: DesignAxisAlign;
    counterAxisAlign?: 'MIN' | 'CENTER' | 'MAX' | 'STRETCH';
}
export type DesignNodeUpsertInput = Omit<DesignNode, 'id' | 'name'> & {
    id?: string;
    name?: string;
    coordinateSpace?: DesignCoordinateSpace;
};
/** 写操作或单节点读取后的真实落盘快照（经布局计算后从 SceneGraph 回读） */
export interface DesignNodeReceipt extends DesignNode {
    worldX: number;
    worldY: number;
    childIds?: string[];
    vectorVertexCount?: number;
    warnings?: string[];
}
export interface DeleteNodesSkippedItem {
    id: string;
    reason: 'not_found' | 'deleted_with_parent';
}
export interface DeleteNodesReceipt {
    removedCount: number;
    removedIds: string[];
    skipped: DeleteNodesSkippedItem[];
}
export interface TextMeasurementResult {
    width: number;
    height: number;
    lineCount: number;
    fontSize: number;
}
export interface LayoutAuditOptions {
    minSeverity?: 'warning' | 'info';
    rules?: string[];
}
export interface LayoutAuditIssueDto {
    code: string;
    severity: 'warning' | 'info';
    nodeId: string;
    nodeName: string;
    message: string;
}
export interface LayoutAuditReportDto {
    ok: boolean;
    nodeCount: number;
    issueCount: number;
    issues: LayoutAuditIssueDto[];
}
export interface SemanticTokenPaletteDto {
    theme: 'light' | 'dark';
    note: string;
    tokens: Array<{
        token: string;
        cssVar: string;
        hex: string;
        category: 'neutral' | 'brand' | 'status';
        description: string;
    }>;
}
export interface DesignCanvasInstance {
    id: string;
    name: string;
    width: number;
    height: number;
    background: string;
    nodes: DesignNode[];
    createdAt: number;
    updatedAt: number;
}
export interface OpenPencilPageSummary {
    id: string;
    name: string;
    active: boolean;
    nodeCount: number;
}
export interface OpenPencilCanvasSummary {
    id: string;
    name: string;
    nodeCount: number;
    updatedAt: number;
    active: boolean;
    pages?: OpenPencilPageSummary[];
}
export interface OpenPencilCanvasDetail {
    id: string;
    name: string;
    infiniteCanvas: true;
    activePageId: string;
    activePageName: string;
    pages: OpenPencilPageSummary[];
    contentBounds: {
        minX: number;
        minY: number;
        width: number;
        height: number;
    };
    selectedNodeId: string | null;
    nodes: DesignNode[];
}
export interface ArrangeGridOptions {
    columns: number;
    gapX: number;
    gapY: number;
    originX?: number;
    originY?: number;
    cellW?: number;
    cellH?: number;
}
export interface DesignBundleTreeNode {
    id: string;
    type: DesignNodeType;
    name: string;
    x: number;
    y: number;
    width: number;
    height: number;
    fill?: string;
    stroke?: string;
    strokeWidth?: number;
    strokeAlign?: DesignStrokeAlign;
    radius?: number;
    opacity?: number;
    text?: string;
    fontSize?: number;
    layoutMode?: DesignLayoutMode;
    itemSpacing?: number;
    padding?: [number, number, number, number];
    children?: DesignBundleTreeNode[];
}
export interface DesignBundleResult {
    canvas: {
        id: string;
        name: string;
        activePageId: string;
        activePageName: string;
        contentBounds: {
            minX: number;
            minY: number;
            width: number;
            height: number;
        };
    };
    theme: 'light' | 'dark';
    tokens: Record<string, string>;
    nodeCount: number;
    tree: DesignBundleTreeNode[];
    svg?: string;
}
export interface OpenPencilBridge {
    listCanvases(): OpenPencilCanvasSummary[];
    inspectCanvas(canvasId?: string): OpenPencilCanvasDetail | null;
    getDesignBundle(options?: {
        canvasId?: string;
        nodeId?: string;
        includeSvg?: boolean;
    }): DesignBundleResult;
    createPage(name?: string, switchTo?: boolean): Promise<{
        id: string;
        name: string;
        active: boolean;
        pages: OpenPencilPageSummary[];
    }>;
    switchTarget(target: {
        canvasId?: string;
        pageId?: string;
    }): Promise<{
        canvasId: string;
        canvasName: string;
        pageId: string;
        pageName: string;
        pages: OpenPencilPageSummary[];
    }>;
    getNodes(nodeIds: string[], canvasId?: string): {
        nodes: DesignNodeReceipt[];
        notFoundIds: string[];
    };
    getTokens(): SemanticTokenPaletteDto;
    getStyleGuide(styleKey: string, forceReload?: boolean): {
        styleKey: string;
        cached: boolean;
        availableKeys: string[];
        content: string;
    };
    measureText(text: string, fontSize: number, maxWidth?: number): TextMeasurementResult;
    checkLayout(canvasId?: string, options?: LayoutAuditOptions): LayoutAuditReportDto;
    upsertNodes(nodes: DesignNodeUpsertInput[], canvasId?: string): DesignNodeReceipt[];
    duplicateNode(nodeId: string, offsetX: number, offsetY: number, options?: {
        parentId?: string;
        count?: number;
        canvasId?: string;
    }): DesignNodeReceipt[];
    arrangeGrid(nodeIds: string[], options: ArrangeGridOptions, canvasId?: string): DesignNodeReceipt[];
    createComponent(nodeId: string, name?: string, canvasId?: string): DesignNodeReceipt;
    instantiateComponent(componentId: string, x: number, y: number, options?: {
        parentId?: string;
        canvasId?: string;
    }): DesignNodeReceipt;
    deleteNodes(nodeIds: string[], canvasId?: string): DeleteNodesReceipt;
    exportSvg(canvasId?: string, nodeId?: string): string;
    exportPng(canvasId?: string, nodeId?: string, scale?: number): Promise<string>;
}
