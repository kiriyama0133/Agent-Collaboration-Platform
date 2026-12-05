import type { Editor } from '@open-pencil/core';
export interface VectorPathOptions {
    fill?: string;
    stroke?: string;
    strokeWidth?: number;
    strokeAlign?: 'INSIDE' | 'CENTER' | 'OUTSIDE';
    viewBox?: string;
}
export declare function buildSvgMarkup(pathData: string, width: number, height: number, options: VectorPathOptions): string;
/**
 * 将 SVG path `d` 字符串或完整 `<svg>...</svg>` 转为真正的 OpenPencil VECTOR / FRAME 矢量节点，
 * 严禁回退成 STAR 占位图形。
 */
export declare function createVectorNodeFromPathData(editor: Editor, params: {
    x: number;
    y: number;
    width: number;
    height: number;
    parentId?: string;
    name?: string;
    opacity?: number;
    pathData: string;
    options: VectorPathOptions;
}): string;
export declare function updateVectorNodePathData(editor: Editor, nodeId: string, width: number, height: number, pathData: string, options: VectorPathOptions): void;
