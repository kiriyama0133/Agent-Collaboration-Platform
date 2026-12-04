export interface PersistedCanvasRecord {
    id: string;
    name: string;
    isPinned?: boolean;
    /** 通过 @open-pencil/core 的 exportFigFile 编码的 .fig 二进制（base64） */
    figBase64?: string;
    updatedAt: number;
}
export interface PersistedDesignState {
    activeCanvasId: string | null;
    canvases: PersistedCanvasRecord[];
}
export declare function bytesToBase64(bytes: Uint8Array): string;
export declare function base64ToArrayBuffer(base64: string): ArrayBuffer;
export declare function loadPersistedCanvases(): PersistedDesignState | null;
export declare function savePersistedCanvases(state: PersistedDesignState): void;
