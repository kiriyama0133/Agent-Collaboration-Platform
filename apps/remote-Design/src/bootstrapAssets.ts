import { setCanvasKitLocator } from '@open-pencil/core/canvaskit'
import { fontManager } from '@open-pencil/core/text'
import canvasKitUrl from '@open-pencil/canvaskit/dist/canvaskit.wasm?url'
import caveatVariable from '@open-pencil/core/assets/CaveatVariable.woff2?url'
import interSemiBold from '@open-pencil/core/assets/Inter-SemiBold.ttf?url'
import interVariableItalic from '@open-pencil/core/assets/InterVariable-Italic.ttf?url'
import interVariable from '@open-pencil/core/assets/InterVariable.ttf?url'
import notoNaskhArabic from '@open-pencil/core/assets/NotoNaskhArabic-Regular.ttf?url'
import emojiMetrics from '@open-pencil/core/assets/OpenPencilEmojiMetrics-Regular.ttf?url'

/**
 * 联邦远程微应用在宿主 origin（如 :3000）下执行，相对路径 `/assets/...` 或 `/@fs/...`
 * 会落到宿主而非本应用（:3004），导致请求 WASM 命中 SPA 回退 HTML。
 * 统一用 `new URL(asset, import.meta.url).href` 锚定到 remote-Design 自己的 origin。
 */
function resolveRemoteAsset(url: string): string {
  return new URL(url, import.meta.url).href
}

const FONT_URLS: Record<string, string> = {
  'CaveatVariable.woff2': resolveRemoteAsset(caveatVariable),
  'Inter-SemiBold.ttf': resolveRemoteAsset(interSemiBold),
  'InterVariable-Italic.ttf': resolveRemoteAsset(interVariableItalic),
  'InterVariable.ttf': resolveRemoteAsset(interVariable),
  'NotoNaskhArabic-Regular.ttf': resolveRemoteAsset(notoNaskhArabic),
  'OpenPencilEmojiMetrics-Regular.ttf': resolveRemoteAsset(emojiMetrics),
}

const resolvedCanvasKitUrl = resolveRemoteAsset(canvasKitUrl)

setCanvasKitLocator(() => resolvedCanvasKitUrl)
fontManager.setBundledFontLocator((file) => FONT_URLS[file] ?? resolveRemoteAsset(`/${file}`))
