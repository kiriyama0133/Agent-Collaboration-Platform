import { z } from '@kiriyama-agent/tool-sdk';
export declare const OPENPENCIL_BRIDGE_KEY: unique symbol;
export interface OpenPencilPageSummary {
    id: string;
    name: string;
    active: boolean;
    nodeCount: number;
}
export interface OpenPencilNode {
    id: string;
    parentId?: string;
    type: 'frame' | 'rect' | 'ellipse' | 'text' | 'path';
    name: string;
    x: number;
    y: number;
    width: number;
    height: number;
    fill?: string;
    stroke?: string;
    strokeWidth?: number;
    strokeAlign?: 'INSIDE' | 'CENTER' | 'OUTSIDE';
    radius?: number;
    opacity?: number;
    text?: string;
    fontSize?: number;
    pathData?: string;
    viewBox?: string;
    layoutMode?: 'NONE' | 'HORIZONTAL' | 'VERTICAL' | 'GRID';
    layoutPositioning?: 'AUTO' | 'ABSOLUTE';
    itemSpacing?: number;
    padding?: number;
    paddingTop?: number;
    paddingRight?: number;
    paddingBottom?: number;
    paddingLeft?: number;
    primaryAxisAlign?: 'MIN' | 'CENTER' | 'MAX' | 'SPACE_BETWEEN';
    counterAxisAlign?: 'MIN' | 'CENTER' | 'MAX' | 'STRETCH';
}
export type OpenPencilNodeUpsertInput = Omit<OpenPencilNode, 'id' | 'name'> & {
    id?: string;
    name?: string;
    coordinateSpace?: 'local' | 'absolute';
};
export interface OpenPencilNodeReceipt extends OpenPencilNode {
    worldX: number;
    worldY: number;
    childIds?: string[];
    vectorVertexCount?: number;
    warnings?: string[];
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
    nodes: OpenPencilNode[];
}
export interface OpenPencilBridge {
    listCanvases(): OpenPencilCanvasSummary[];
    inspectCanvas(canvasId?: string): OpenPencilCanvasDetail | null;
    getDesignBundle(options?: {
        canvasId?: string;
        nodeId?: string;
        includeSvg?: boolean;
    }): Record<string, unknown>;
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
        nodes: OpenPencilNodeReceipt[];
        notFoundIds: string[];
    };
    getTokens(): {
        theme: 'light' | 'dark';
        note: string;
        tokens: Array<{
            token: string;
            cssVar: string;
            hex: string;
            category: 'neutral' | 'brand' | 'status';
            description: string;
        }>;
    };
    getStyleGuide(styleKey: string, forceReload?: boolean): {
        styleKey: string;
        cached: boolean;
        availableKeys: string[];
        content: string;
    };
    measureText(text: string, fontSize: number, maxWidth?: number): {
        width: number;
        height: number;
        lineCount: number;
        fontSize: number;
    };
    checkLayout(canvasId?: string, options?: {
        minSeverity?: 'warning' | 'info';
        rules?: string[];
    }): {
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
    upsertNodes(nodes: OpenPencilNodeUpsertInput[], canvasId?: string): OpenPencilNodeReceipt[];
    duplicateNode(nodeId: string, offsetX: number, offsetY: number, options?: {
        parentId?: string;
        count?: number;
        canvasId?: string;
    }): OpenPencilNodeReceipt[];
    arrangeGrid(nodeIds: string[], options: {
        columns: number;
        gapX: number;
        gapY: number;
        originX?: number;
        originY?: number;
        cellW?: number;
        cellH?: number;
    }, canvasId?: string): OpenPencilNodeReceipt[];
    createComponent(nodeId: string, name?: string, canvasId?: string): OpenPencilNodeReceipt;
    instantiateComponent(componentId: string, x: number, y: number, options?: {
        parentId?: string;
        canvasId?: string;
    }): OpenPencilNodeReceipt;
    deleteNodes(nodeIds: string[], canvasId?: string): {
        removedCount: number;
        removedIds: string[];
        skipped: Array<{
            id: string;
            reason: 'not_found' | 'deleted_with_parent';
        }>;
    };
    exportSvg(canvasId?: string, nodeId?: string): string;
    exportPng(canvasId?: string, nodeId?: string, scale?: number): Promise<string>;
}
export interface OpenPencilPluginConfig extends Record<string, unknown> {
    defaultExportFormat?: 'svg' | 'png';
    exportScale?: number;
}
export declare const pencilListCanvasesTool: import("@kiriyama-agent/tool-sdk").DefinedTool<Record<string, never>, OpenPencilPluginConfig>;
export declare const pencilCreatePageTool: import("@kiriyama-agent/tool-sdk").DefinedTool<{
    name: z.ZodOptional<z.ZodString>;
    switchTo: z.ZodOptional<z.ZodBoolean>;
}, Record<string, unknown>>;
export declare const pencilSwitchPageTool: import("@kiriyama-agent/tool-sdk").DefinedTool<{
    canvasId: z.ZodOptional<z.ZodString>;
    pageId: z.ZodOptional<z.ZodString>;
}, Record<string, unknown>>;
export declare const pencilInspectCanvasTool: import("@kiriyama-agent/tool-sdk").DefinedTool<{
    canvasId: z.ZodOptional<z.ZodString>;
}, Record<string, unknown>>;
export declare const pencilGetDesignBundleTool: import("@kiriyama-agent/tool-sdk").DefinedTool<{
    canvasId: z.ZodOptional<z.ZodString>;
    nodeId: z.ZodOptional<z.ZodString>;
    includeSvg: z.ZodOptional<z.ZodBoolean>;
    includePreview: z.ZodOptional<z.ZodBoolean>;
}, Record<string, unknown>>;
export declare const pencilGetNodeTool: import("@kiriyama-agent/tool-sdk").DefinedTool<{
    canvasId: z.ZodOptional<z.ZodString>;
    nodeIds: z.ZodArray<z.ZodString>;
}, Record<string, unknown>>;
export declare const pencilMeasureTextTool: import("@kiriyama-agent/tool-sdk").DefinedTool<{
    text: z.ZodString;
    fontSize: z.ZodNumber;
    maxWidth: z.ZodOptional<z.ZodNumber>;
}, Record<string, unknown>>;
export declare const pencilGetTokensTool: import("@kiriyama-agent/tool-sdk").DefinedTool<{}, Record<string, unknown>>;
export declare const pencilGetStyleGuideTool: import("@kiriyama-agent/tool-sdk").DefinedTool<{
    styleKey: z.ZodString;
    forceReload: z.ZodOptional<z.ZodBoolean>;
}, Record<string, unknown>>;
export declare const pencilUpsertNodesTool: import("@kiriyama-agent/tool-sdk").DefinedTool<{
    canvasId: z.ZodOptional<z.ZodString>;
    nodes: z.ZodArray<z.ZodObject<{
        id: z.ZodOptional<z.ZodString>;
        parentId: z.ZodOptional<z.ZodString>;
        coordinateSpace: z.ZodOptional<z.ZodEnum<{
            local: "local";
            absolute: "absolute";
        }>>;
        type: z.ZodEnum<{
            frame: "frame";
            rect: "rect";
            ellipse: "ellipse";
            text: "text";
            path: "path";
        }>;
        name: z.ZodOptional<z.ZodString>;
        x: z.ZodNumber;
        y: z.ZodNumber;
        width: z.ZodNumber;
        height: z.ZodNumber;
        fill: z.ZodOptional<z.ZodString>;
        stroke: z.ZodOptional<z.ZodString>;
        strokeWidth: z.ZodOptional<z.ZodNumber>;
        strokeAlign: z.ZodOptional<z.ZodEnum<{
            CENTER: "CENTER";
            INSIDE: "INSIDE";
            OUTSIDE: "OUTSIDE";
        }>>;
        radius: z.ZodOptional<z.ZodNumber>;
        opacity: z.ZodOptional<z.ZodNumber>;
        text: z.ZodOptional<z.ZodString>;
        fontSize: z.ZodOptional<z.ZodNumber>;
        pathData: z.ZodOptional<z.ZodString>;
        viewBox: z.ZodOptional<z.ZodString>;
        layoutMode: z.ZodOptional<z.ZodEnum<{
            NONE: "NONE";
            HORIZONTAL: "HORIZONTAL";
            VERTICAL: "VERTICAL";
        }>>;
        layoutPositioning: z.ZodOptional<z.ZodEnum<{
            AUTO: "AUTO";
            ABSOLUTE: "ABSOLUTE";
        }>>;
        itemSpacing: z.ZodOptional<z.ZodNumber>;
        padding: z.ZodOptional<z.ZodNumber>;
        paddingTop: z.ZodOptional<z.ZodNumber>;
        paddingRight: z.ZodOptional<z.ZodNumber>;
        paddingBottom: z.ZodOptional<z.ZodNumber>;
        paddingLeft: z.ZodOptional<z.ZodNumber>;
        primaryAxisAlign: z.ZodOptional<z.ZodEnum<{
            MIN: "MIN";
            CENTER: "CENTER";
            MAX: "MAX";
            SPACE_BETWEEN: "SPACE_BETWEEN";
        }>>;
        counterAxisAlign: z.ZodOptional<z.ZodEnum<{
            MIN: "MIN";
            CENTER: "CENTER";
            MAX: "MAX";
            STRETCH: "STRETCH";
        }>>;
    }, z.core.$strip>>;
}, Record<string, unknown>>;
export declare const pencilDuplicateNodeTool: import("@kiriyama-agent/tool-sdk").DefinedTool<{
    canvasId: z.ZodOptional<z.ZodString>;
    nodeId: z.ZodString;
    offsetX: z.ZodNumber;
    offsetY: z.ZodNumber;
    parentId: z.ZodOptional<z.ZodString>;
    count: z.ZodOptional<z.ZodNumber>;
}, Record<string, unknown>>;
export declare const pencilArrangeGridTool: import("@kiriyama-agent/tool-sdk").DefinedTool<{
    canvasId: z.ZodOptional<z.ZodString>;
    nodeIds: z.ZodArray<z.ZodString>;
    columns: z.ZodNumber;
    gapX: z.ZodNumber;
    gapY: z.ZodNumber;
    originX: z.ZodOptional<z.ZodNumber>;
    originY: z.ZodOptional<z.ZodNumber>;
    cellW: z.ZodOptional<z.ZodNumber>;
    cellH: z.ZodOptional<z.ZodNumber>;
}, Record<string, unknown>>;
export declare const pencilCreateComponentTool: import("@kiriyama-agent/tool-sdk").DefinedTool<{
    canvasId: z.ZodOptional<z.ZodString>;
    nodeId: z.ZodString;
    name: z.ZodOptional<z.ZodString>;
}, Record<string, unknown>>;
export declare const pencilInstantiateComponentTool: import("@kiriyama-agent/tool-sdk").DefinedTool<{
    canvasId: z.ZodOptional<z.ZodString>;
    componentId: z.ZodString;
    x: z.ZodNumber;
    y: z.ZodNumber;
    parentId: z.ZodOptional<z.ZodString>;
}, Record<string, unknown>>;
export declare const pencilDeleteNodesTool: import("@kiriyama-agent/tool-sdk").DefinedTool<{
    canvasId: z.ZodOptional<z.ZodString>;
    nodeIds: z.ZodArray<z.ZodString>;
}, Record<string, unknown>>;
export declare const pencilCheckLayoutTool: import("@kiriyama-agent/tool-sdk").DefinedTool<{
    canvasId: z.ZodOptional<z.ZodString>;
    minSeverity: z.ZodOptional<z.ZodEnum<{
        warning: "warning";
        info: "info";
    }>>;
    rules: z.ZodOptional<z.ZodArray<z.ZodString>>;
}, Record<string, unknown>>;
export declare const pencilRenderPreviewTool: import("@kiriyama-agent/tool-sdk").DefinedTool<{
    canvasId: z.ZodOptional<z.ZodString>;
    nodeId: z.ZodOptional<z.ZodString>;
    scale: z.ZodOptional<z.ZodNumber>;
}, Record<string, unknown>>;
export declare const pencilExportAssetTool: import("@kiriyama-agent/tool-sdk").DefinedTool<{
    canvasId: z.ZodOptional<z.ZodString>;
    nodeId: z.ZodOptional<z.ZodString>;
    format: z.ZodOptional<z.ZodEnum<{
        svg: "svg";
        png: "png";
    }>>;
}, Record<string, unknown>>;
export declare const openPencilPlugin: import("@kiriyama-agent/tool-sdk").DefinedToolPlugin<OpenPencilPluginConfig>;
export default openPencilPlugin;
