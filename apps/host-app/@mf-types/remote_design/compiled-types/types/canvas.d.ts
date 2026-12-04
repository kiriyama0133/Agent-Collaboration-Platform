export declare const OPENPENCIL_BRIDGE_KEY: unique symbol;
export type DesignNodeType = 'frame' | 'rect' | 'ellipse' | 'text' | 'path';
export type DesignLayoutMode = 'NONE' | 'HORIZONTAL' | 'VERTICAL' | 'GRID';
export type DesignAxisAlign = 'MIN' | 'CENTER' | 'MAX' | 'SPACE_BETWEEN';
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
    radius?: number;
    opacity?: number;
    text?: string;
    fontSize?: number;
    pathData?: string;
    layoutMode?: DesignLayoutMode;
    itemSpacing?: number;
    padding?: number;
    paddingTop?: number;
    paddingRight?: number;
    paddingBottom?: number;
    paddingLeft?: number;
    primaryAxisAlign?: DesignAxisAlign;
    counterAxisAlign?: 'MIN' | 'CENTER' | 'MAX' | 'STRETCH';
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
export interface OpenPencilCanvasSummary {
    id: string;
    name: string;
    width: number;
    height: number;
    nodeCount: number;
    updatedAt: number;
    active: boolean;
}
export interface OpenPencilCanvasDetail {
    id: string;
    name: string;
    width: number;
    height: number;
    background: string;
    selectedNodeId: string | null;
    nodes: DesignNode[];
}
export interface OpenPencilBridge {
    listCanvases(): OpenPencilCanvasSummary[];
    inspectCanvas(canvasId?: string): OpenPencilCanvasDetail | null;
    getTokens(): Array<{
        token: string;
        cssVar: string;
        hex: string;
        description: string;
    }>;
    getStyleGuide(styleKey: string, forceReload?: boolean): {
        styleKey: string;
        cached: boolean;
        availableKeys: string[];
        content: string;
    };
    checkLayout(canvasId?: string): {
        ok: boolean;
        nodeCount: number;
        issueCount: number;
        issues: Array<{
            code: string;
            severity: 'warning' | 'info';
            nodeId: string;
            nodeName: string;
            message: string;
        }>;
    };
    upsertNodes(nodes: Array<Omit<DesignNode, 'id' | 'name'> & {
        id?: string;
        name?: string;
    }>, canvasId?: string): DesignNode[];
    deleteNodes(nodeIds: string[], canvasId?: string): number;
    exportSvg(canvasId?: string, nodeId?: string): string;
    exportPng(canvasId?: string, nodeId?: string, scale?: number): Promise<string>;
}
