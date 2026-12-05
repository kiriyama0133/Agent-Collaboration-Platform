export interface PersistedCanvasRecord {
    id: string;
    name: string;
    isPinned?: boolean;
    /** 兼容旧版 localStorage base64 字段；新数据全部写入 IndexedDB 避免 5MB 配额溢出 */
    figBase64?: string;
    updatedAt: number;
}
export interface PersistedDesignState {
    activeCanvasId: string | null;
    canvases: PersistedCanvasRecord[];
}
export declare function bytesToBase64(bytes: Uint8Array): string;
export declare function base64ToArrayBuffer(base64: string): ArrayBuffer;
export declare function saveCanvasFigBytes(canvasId: string, bytes: Uint8Array): Promise<boolean>;
export declare function loadCanvasFigBytes(canvasId: string): Promise<ArrayBuffer | null>;
export declare function deleteCanvasFigBytes(canvasId: string): Promise<void>;
export declare function loadPersistedCanvases(): PersistedDesignState | null;
export declare function loadPersistedCanvasesAsync(): Promise<PersistedDesignState | null>;
/** 仅在 localStorage 保存轻量元信息列表；桌面端同步写入原生磁盘 manifest.json */
export declare function savePersistedCanvases(state: PersistedDesignState): void;
