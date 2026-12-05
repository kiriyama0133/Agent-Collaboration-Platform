const LOBE_ICON_BASE = 'https://unpkg.com/@lobehub/icons-static-svg@1.106.0/icons'

/** 带 -color 的是彩色版，其余为 currentColor 单色 */
export function lobeIconUrl(icon: string): string {
  return `${LOBE_ICON_BASE}/${icon}.svg`
}
