import type { SemanticTokenPaletteDto } from '../types/canvas';
export interface SemanticColorToken {
    token: string;
    cssVar: string;
    hex: string;
    category: 'neutral' | 'brand' | 'status';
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
export declare function getSemanticTokenPalette(): SemanticTokenPaletteDto;
export declare function resolveColorInput(input?: string): RgbaColor | null;
