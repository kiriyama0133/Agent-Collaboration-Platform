export declare function setStyleGuideSession(sessionKey: string): void;
export declare function resetStyleGuideSession(sessionKey?: string): void;
export declare function listStyleGuideKeys(): string[];
export interface StyleGuideResult {
    styleKey: string;
    cached: boolean;
    availableKeys: string[];
    content: string;
}
export declare function getDesignStyleGuide(styleKey: string, forceReload?: boolean): StyleGuideResult;
