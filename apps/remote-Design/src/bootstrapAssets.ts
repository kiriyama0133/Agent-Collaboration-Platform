import { setCanvasKitLocator } from '@open-pencil/core/canvaskit'
import { setFigCanvasCompressor } from '@open-pencil/core/io/formats/fig'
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

const FIG_HEADERS: Record<'design' | 'board', string> = {
  design: 'fig-kiwi',
  board: 'fig-jam.',
}

async function deflateRawBytes(raw: Uint8Array): Promise<Uint8Array> {
  const copy = new Uint8Array(raw.byteLength)
  copy.set(raw)
  const stream = new Blob([copy]).stream().pipeThrough(new CompressionStream('deflate-raw'))
  return new Uint8Array(await new Response(stream).arrayBuffer())
}

/**
 * 覆盖 `@open-pencil/core` 默认的 `.fig` 导出 Worker 压缩器：
 * 在 Module Federation 跨源加载（宿主 :3000 加载远程 :3004）及 Vite 预构建产物中，
 * `new Worker(new URL('./worker.js', import.meta.url))` 会触发跨域 SecurityError / 404，
 * 导致 `exportFigFile` 每次保存都直接抛错、画布无法落盘。
 * 改用标准浏览器 `CompressionStream('deflate-raw')` 在主线程封装标准 `fig-kiwi` 容器，
 * `parseFigFile` 原生支持 raw-deflate 解压，彻底解决自动保存与手动导出 `.fig` 失败问题。
 */
setFigCanvasCompressor(async (parts) => {
  const compressed = await deflateRawBytes(parts.kiwiData)
  const header = new TextEncoder().encode(FIG_HEADERS[parts.kind] ?? 'fig-kiwi')
  const total = 16 + parts.schemaDeflated.length + 4 + compressed.length
  const out = new Uint8Array(total)
  const view = new DataView(out.buffer)
  out.set(header, 0)
  view.setUint32(8, parts.figKiwiVersion ?? 101, true)
  let offset = 12
  view.setUint32(offset, parts.schemaDeflated.length, true)
  offset += 4
  out.set(parts.schemaDeflated, offset)
  offset += parts.schemaDeflated.length
  view.setUint32(offset, compressed.length, true)
  offset += 4
  out.set(compressed, offset)
  return out
})
