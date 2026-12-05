export interface StoredCanvasManifest {
    activeCanvasId?: string | null;
    canvases?: Array<{
        id: string;
        name: string;
        updatedAt?: number;
    }>;
}
export declare function readWebCanvasManifest(): StoredCanvasManifest | null;
