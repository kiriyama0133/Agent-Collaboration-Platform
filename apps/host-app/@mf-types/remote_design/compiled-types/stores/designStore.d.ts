import '../bootstrapAssets';
import { type Editor } from '@open-pencil/core';
import { type PersistedCanvasRecord } from '../composables/useDesignPersistence';
export declare function getDesignEditor(): Editor;
export declare const useDesignStore: import("pinia").StoreDefinition<"openpencil-design", Pick<{
    editor: Editor;
    canvases: import("vue").Ref<{
        id: string;
        name: string;
        isPinned?: boolean | undefined;
        figBase64?: string | undefined;
        updatedAt: number;
    }[], PersistedCanvasRecord[] | {
        id: string;
        name: string;
        isPinned?: boolean | undefined;
        figBase64?: string | undefined;
        updatedAt: number;
    }[]>;
    sortedCanvases: import("vue").ComputedRef<PersistedCanvasRecord[]>;
    activeCanvasId: import("vue").Ref<string, string>;
    activeCanvas: import("vue").ComputedRef<PersistedCanvasRecord | null>;
    ensureHydrated: () => Promise<void>;
    saveActiveCanvas: () => Promise<void>;
    createCanvas: (name: string) => Promise<PersistedCanvasRecord>;
    selectCanvas: (canvasId: string) => Promise<void>;
    renameCanvas: (canvasId: string, newName: string) => void;
    togglePinCanvas: (canvasId: string) => boolean;
    deleteCanvas: (canvasId: string) => Promise<void>;
    importFigFromFile: (file: File) => Promise<PersistedCanvasRecord>;
    exportSvgMarkup: (nodeId?: string, includeSelectionFallback?: boolean) => string;
    exportPngDataUrl: (nodeId?: string, scale?: number, includeSelectionFallback?: boolean) => Promise<string>;
    exportFigBytes: () => Promise<Uint8Array>;
}, "activeCanvasId" | "editor" | "canvases">, Pick<{
    editor: Editor;
    canvases: import("vue").Ref<{
        id: string;
        name: string;
        isPinned?: boolean | undefined;
        figBase64?: string | undefined;
        updatedAt: number;
    }[], PersistedCanvasRecord[] | {
        id: string;
        name: string;
        isPinned?: boolean | undefined;
        figBase64?: string | undefined;
        updatedAt: number;
    }[]>;
    sortedCanvases: import("vue").ComputedRef<PersistedCanvasRecord[]>;
    activeCanvasId: import("vue").Ref<string, string>;
    activeCanvas: import("vue").ComputedRef<PersistedCanvasRecord | null>;
    ensureHydrated: () => Promise<void>;
    saveActiveCanvas: () => Promise<void>;
    createCanvas: (name: string) => Promise<PersistedCanvasRecord>;
    selectCanvas: (canvasId: string) => Promise<void>;
    renameCanvas: (canvasId: string, newName: string) => void;
    togglePinCanvas: (canvasId: string) => boolean;
    deleteCanvas: (canvasId: string) => Promise<void>;
    importFigFromFile: (file: File) => Promise<PersistedCanvasRecord>;
    exportSvgMarkup: (nodeId?: string, includeSelectionFallback?: boolean) => string;
    exportPngDataUrl: (nodeId?: string, scale?: number, includeSelectionFallback?: boolean) => Promise<string>;
    exportFigBytes: () => Promise<Uint8Array>;
}, "sortedCanvases" | "activeCanvas">, Pick<{
    editor: Editor;
    canvases: import("vue").Ref<{
        id: string;
        name: string;
        isPinned?: boolean | undefined;
        figBase64?: string | undefined;
        updatedAt: number;
    }[], PersistedCanvasRecord[] | {
        id: string;
        name: string;
        isPinned?: boolean | undefined;
        figBase64?: string | undefined;
        updatedAt: number;
    }[]>;
    sortedCanvases: import("vue").ComputedRef<PersistedCanvasRecord[]>;
    activeCanvasId: import("vue").Ref<string, string>;
    activeCanvas: import("vue").ComputedRef<PersistedCanvasRecord | null>;
    ensureHydrated: () => Promise<void>;
    saveActiveCanvas: () => Promise<void>;
    createCanvas: (name: string) => Promise<PersistedCanvasRecord>;
    selectCanvas: (canvasId: string) => Promise<void>;
    renameCanvas: (canvasId: string, newName: string) => void;
    togglePinCanvas: (canvasId: string) => boolean;
    deleteCanvas: (canvasId: string) => Promise<void>;
    importFigFromFile: (file: File) => Promise<PersistedCanvasRecord>;
    exportSvgMarkup: (nodeId?: string, includeSelectionFallback?: boolean) => string;
    exportPngDataUrl: (nodeId?: string, scale?: number, includeSelectionFallback?: boolean) => Promise<string>;
    exportFigBytes: () => Promise<Uint8Array>;
}, "ensureHydrated" | "saveActiveCanvas" | "createCanvas" | "selectCanvas" | "renameCanvas" | "togglePinCanvas" | "deleteCanvas" | "importFigFromFile" | "exportSvgMarkup" | "exportPngDataUrl" | "exportFigBytes">>;
