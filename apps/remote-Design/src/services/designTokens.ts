import type { SemanticTokenPaletteDto } from '../types/canvas'

export interface SemanticColorToken {
  token: string
  cssVar: string
  hex: string
  category: 'neutral' | 'brand' | 'status'
  description: string
}

export interface RgbaColor {
  r: number
  g: number
  b: number
  a: number
}

interface TokenSpec {
  token: string
  cssVar: string
  category: 'neutral' | 'brand' | 'status'
  description: string
}

const TOKEN_SPECS: readonly TokenSpec[] = [
  { token: '$bg', cssVar: '--background', category: 'neutral', description: 'Page / canvas base background' },
  { token: '$surface', cssVar: '--card', category: 'neutral', description: 'Elevated card / panel surface' },
  { token: '$surface-muted', cssVar: '--muted', category: 'neutral', description: 'Subtle secondary container surface' },
  { token: '$border', cssVar: '--border', category: 'neutral', description: 'Default divider and card stroke' },
  { token: '$foreground', cssVar: '--foreground', category: 'neutral', description: 'Primary headings and body text' },
  { token: '$muted-foreground', cssVar: '--muted-foreground', category: 'neutral', description: 'Secondary captions and subtitles' },
  { token: '$primary', cssVar: '--primary', category: 'brand', description: 'Host brand primary accent / CTA fill' },
  { token: '$primary-foreground', cssVar: '--primary-foreground', category: 'brand', description: 'Text/icon on primary fill' },
  { token: '$secondary', cssVar: '--secondary', category: 'neutral', description: 'Secondary button / badge fill' },
  { token: '$accent', cssVar: '--accent', category: 'brand', description: 'Hover / subtle highlighted surface' },
  { token: '$destructive', cssVar: '--destructive', category: 'status', description: 'Error / danger indicator' },
]

function channelToHex(value: number): string {
  return Math.max(0, Math.min(255, Math.round(value * 255)))
    .toString(16)
    .padStart(2, '0')
}

export function rgbaToHex(color?: { r: number; g: number; b: number }): string | undefined {
  if (!color) return undefined
  return `#${channelToHex(color.r)}${channelToHex(color.g)}${channelToHex(color.b)}`
}

let probeCtx: CanvasRenderingContext2D | null | undefined

function getProbeContext(): CanvasRenderingContext2D | null {
  if (probeCtx !== undefined) return probeCtx
  if (typeof document === 'undefined') {
    probeCtx = null
    return null
  }
  const canvas = document.createElement('canvas')
  canvas.width = 1
  canvas.height = 1
  probeCtx = canvas.getContext('2d', { willReadFrequently: true })
  return probeCtx
}

/**
 * 借助 1x1 Canvas 把任意 CSS 颜色（hex / rgb / hsl / oklch / var(...)）精确采样为 sRGB。
 * 这样设计稿语义 token 始终与当前宿主主题（浅色/深色）保持一致，无硬编码色值。
 */
function parseCssColorViaCanvas(cssColor: string): RgbaColor | null {
  const ctx = getProbeContext()
  if (!ctx) return null
  ctx.clearRect(0, 0, 1, 1)
  ctx.fillStyle = 'rgba(0, 0, 0, 0)'
  ctx.fillStyle = cssColor
  ctx.fillRect(0, 0, 1, 1)
  const data = ctx.getImageData(0, 0, 1, 1).data
  return {
    r: data[0] / 255,
    g: data[1] / 255,
    b: data[2] / 255,
    a: data[3] / 255,
  }
}

export function listSemanticTokens(): SemanticColorToken[] {
  const styles =
    typeof document !== 'undefined' && typeof getComputedStyle === 'function'
      ? getComputedStyle(document.documentElement)
      : null

  return TOKEN_SPECS.map((spec) => {
    const raw = styles?.getPropertyValue(spec.cssVar).trim() ?? ''
    const rgba = raw ? parseCssColorViaCanvas(raw) : null
    return {
      token: spec.token,
      cssVar: spec.cssVar,
      hex: rgbaToHex(rgba ?? undefined) ?? raw,
      category: spec.category,
      description: spec.description,
    }
  })
}

export function getSemanticTokenPalette(): SemanticTokenPaletteDto {
  const isDark =
    typeof document !== 'undefined' && document.documentElement.classList.contains('dark')
  const tokens = listSemanticTokens()
  const primaryHex = tokens.find((item) => item.token === '$primary')?.hex ?? ''

  return {
    theme: isDark ? 'dark' : 'light',
    note: `Tokens reflect the live host ${isDark ? 'dark' : 'light'} theme ($primary=${primaryHex}). Use neutral tokens ($bg, $surface, $surface-muted, $border, $foreground, $muted-foreground) for 85%+ of surfaces and reserve $primary strictly for primary CTAs/active states.`,
    tokens,
  }
}

export function resolveColorInput(input?: string): RgbaColor | null {
  if (!input) return null
  const trimmed = input.trim()
  if (!trimmed) return null

  if (trimmed.startsWith('$')) {
    const spec = TOKEN_SPECS.find((item) => item.token.toLowerCase() === trimmed.toLowerCase())
    if (!spec || typeof document === 'undefined') return null
    const raw = getComputedStyle(document.documentElement).getPropertyValue(spec.cssVar).trim()
    return raw ? parseCssColorViaCanvas(raw) : null
  }

  const clean = trimmed.replace(/^#/, '')
  if (clean.length === 6 || clean.length === 8) {
    const num = Number.parseInt(clean.slice(0, 6), 16)
    if (!Number.isNaN(num)) {
      const alpha = clean.length === 8 ? Number.parseInt(clean.slice(6, 8), 16) / 255 : 1
      return {
        r: ((num >> 16) & 255) / 255,
        g: ((num >> 8) & 255) / 255,
        b: (num & 255) / 255,
        a: Number.isNaN(alpha) ? 1 : alpha,
      }
    }
  }

  return parseCssColorViaCanvas(trimmed)
}
