export interface SemanticColorToken {
    token: string;
    cssVar: string;
    hex: string;
    description: string;
}
export interface RgbaColor {
    r: number;
    g: number;
    b: number;
    a: number;
}
export declare function rgbaToHex(color?: {
    r: number;
    g: number;
    b: number;
}): string | undefined;
export declare function listSemanticTokens(): SemanticColorToken[];
export declare function resolveColorInput(input?: string): RgbaColor | null;
