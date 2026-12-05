import type { ChatAttachmentDto } from '@agent/api-client';
export interface CanvasReference {
    id: string;
    name: string;
}
export interface CanvasMentionItem extends CanvasReference {
    active: boolean;
    nodeCount?: number;
    updatedAt?: number;
}
/**
 * 列出当前所有可引用的 OpenPencil 画布实例：
 * 1. 若 OpenPencil 微应用已挂载，直接读活桥（含实时图层数与激活状态）；
 * 2. 否则依次回退读取桌面端原生磁盘 manifest 或 Web localStorage 清单，实现零耦合跨应用协作。
 */
export declare function listReferenceableCanvases(): Promise<CanvasMentionItem[]>;
/**
 * 若被引用的画布恰好是当前活画布，顺带导出一次 PNG 缩略预览作为多模态附图，
 * 让开发 Agent 第一轮就能直接“看见”设计稿效果而无需多跑一轮导出。
 */
export declare function captureActiveCanvasAttachment(canvas: CanvasReference): Promise<ChatAttachmentDto | null>;
