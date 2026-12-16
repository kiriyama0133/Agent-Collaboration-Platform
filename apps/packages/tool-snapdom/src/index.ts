import { definePlugin, defineTool, z, type ToolImageOutput } from '@kiriyama-agent/plugin-tool'

export const SCREENSHOT_TOOL_NAME = 'capture_screenshot'

const DEFAULT_MAX_WIDTH = 1280
const DEFAULT_QUALITY = 0.85

export interface SnapdomPluginConfig extends Record<string, unknown> {
  maxWidth?: number
  quality?: number
}

function pad(value: number): string {
  return String(value).padStart(2, '0')
}

function timestampSlug(): string {
  const now = new Date()
  return `${now.getFullYear()}${pad(now.getMonth() + 1)}${pad(now.getDate())}-${pad(now.getHours())}${pad(now.getMinutes())}${pad(now.getSeconds())}`
}

function base64Bytes(dataUrl: string): number {
  const comma = dataUrl.indexOf(',')
  if (comma < 0) return 0
  return Math.round(((dataUrl.length - comma - 1) * 3) / 4)
}

function clampWidth(value: number | undefined, maxWidth: number): number {
  if (typeof value !== 'number' || !Number.isFinite(value)) return maxWidth
  return Math.min(maxWidth, Math.max(320, Math.round(value)))
}

function clampQuality(value: number | undefined): number {
  if (typeof value !== 'number' || !Number.isFinite(value)) return DEFAULT_QUALITY
  return Math.min(1, Math.max(0.1, value))
}

/**
 * 基于 @zumer/snapdom 的浏览器截图工具（使用 @kiriyama-agent/tool-sdk 定义）
 * snapdom 动态懒加载：没让模型截图之前，不进首屏产物。
 */
export const captureScreenshotTool = defineTool({
  name: SCREENSHOT_TOOL_NAME,
  description:
    'Capture the page the user is currently looking at and return it as an image you can see. ' +
    'Use it when the answer depends on what is actually rendered: layout bugs, styling issues, ' +
    'visual regressions, or the user saying "this looks wrong". ' +
    'Defaults to the whole app view; pass a CSS selector to capture a single element instead.',
  parameters: z
    .object({
      selector: z
        .string()
        .optional()
        .describe('CSS selector of the element to capture. Omit to capture the whole app view.'),
      width: z
        .number()
        .optional()
        .describe(`Output width in CSS px, capped at ${DEFAULT_MAX_WIDTH}. Defaults to ${DEFAULT_MAX_WIDTH}.`),
      note: z
        .string()
        .optional()
        .describe('Optional one-line note about what you are trying to check in this screenshot.'),
    })
    .strict(),
  async execute(args, context) {
    const config = context.config as SnapdomPluginConfig
    const maxWidth =
      typeof config.maxWidth === 'number' && Number.isFinite(config.maxWidth)
        ? Math.max(320, Math.round(config.maxWidth))
        : DEFAULT_MAX_WIDTH
    const quality = clampQuality(config.quality)

    const selector = args.selector?.trim() ?? ''
    const target = selector ? document.querySelector(selector) : context.getRootElement?.()

    if (!target) {
      throw new Error(selector ? `页面上没有匹配 ${selector} 的元素` : '没有可截图的页面元素')
    }

    context.logger.info(`Capturing screenshot of ${selector || 'app root'}`)

    const { snapdom } = await import('@zumer/snapdom')
    const capture = await snapdom(target as HTMLElement, {
      width: clampWidth(args.width, maxWidth),
      dpr: 1,
      backgroundColor: '#ffffff',
      // 截图工具自己的预览、临时浮层不该进画面
      exclude: '[data-snapshot-ignore]',
      excludeMode: 'remove',
    })

    const canvas = await capture.toCanvas()
    const dataUrl = canvas.toDataURL('image/jpeg', quality)

    const image: ToolImageOutput = {
      name: `screenshot-${timestampSlug()}.jpg`,
      mediaType: 'image/jpeg',
      dataUrl,
      size: base64Bytes(dataUrl),
    }

    const note = args.note?.trim() ? ` (${args.note.trim()})` : ''

    return {
      content: `Captured ${canvas.width}x${canvas.height}px of ${selector || 'the app view'}${note}.`,
      images: [image],
    }
  },
})

export const snapdomPlugin = definePlugin<SnapdomPluginConfig>({
  manifest: {
    id: 'com.kiriyama.snapdom-screenshot',
    name: 'SnapDOM Screenshot Tool',
    version: '1.0.0',
    description:
      'Capture the current page or a specific DOM element as a JPEG image for multimodal visual inspection.',
    icon: "data:image/svg+xml;utf8,%3Csvg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 24 24' fill='none' stroke='%236750a4' stroke-width='2' stroke-linecap='round' stroke-linejoin='round'%3E%3Cpath d='M14.5 4h-5L7 7H4a2 2 0 0 0-2 2v9a2 2 0 0 0 2 2h16a2 2 0 0 0 2-2V9a2 2 0 0 0-2-2h-3l-2.5-3z'/%3E%3Ccircle cx='12' cy='13' r='3'/%3E%3C/svg%3E",
    author: 'Kiriyama Agent',
    runtime: 'browser',
    config: [
      {
        key: 'maxWidth',
        label: 'Max Output Width (px)',
        type: 'number',
        required: false,
        defaultValue: DEFAULT_MAX_WIDTH,
      },
      {
        key: 'quality',
        label: 'JPEG Quality (0.1 - 1.0)',
        type: 'number',
        required: false,
        defaultValue: DEFAULT_QUALITY,
      },
    ],
  },
  tools: [captureScreenshotTool],
})

export default snapdomPlugin
