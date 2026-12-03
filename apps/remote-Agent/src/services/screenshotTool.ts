import type { AgentImage, AgentTool } from '@agent/fs/tools'
import { base64Bytes, timestampSlug } from './images'

export const SCREENSHOT_TOOL_NAME = 'capture_screenshot'

// 截图是给模型看的，不是给打印店看的：1280 宽足够判断布局，再大只是多花 token
const MAX_WIDTH = 1280
const QUALITY = 0.85

/**
 * 把当前页面截成一张图交给模型。这是纯前端工具：DOM 只在这里存在，后端拿不到渲染结果，
 * 所以声明上报给后端、执行留在浏览器——和文件工具一样是伪工具。
 *
 * snapdom 动态加载：没让模型截图之前，这一百多 KB 不该进首屏。
 */
export function createScreenshotTool(root: () => Element | null | undefined): AgentTool {
  return {
    definition: {
      name: SCREENSHOT_TOOL_NAME,
      description:
        'Capture the page the user is currently looking at and return it as an image you can see. ' +
        'Use it when the answer depends on what is actually rendered: layout bugs, styling issues, ' +
        'visual regressions, or the user saying "this looks wrong". ' +
        'Defaults to the whole app view; pass a CSS selector to capture a single element instead.',
      parameters: {
        type: 'object',
        properties: {
          selector: {
            type: 'string',
            description: 'CSS selector of the element to capture. Omit to capture the whole app view.',
          },
          width: {
            type: 'number',
            description: `Output width in CSS px, capped at ${MAX_WIDTH}. Defaults to ${MAX_WIDTH}.`,
          },
          note: {
            type: 'string',
            description: 'Optional one-line note about what you are trying to check in this screenshot.',
          },
        },
        additionalProperties: false,
      },
    },

    async execute(args) {
      const selector = typeof args.selector === 'string' ? args.selector.trim() : ''
      const target = selector ? document.querySelector(selector) : root()

      // 让模型知道它给的 selector 没命中，而不是收到一张空白图后自己瞎猜
      if (!target) throw new Error(selector ? `页面上没有匹配 ${selector} 的元素` : '没有可截图的页面元素')

      const { snapdom } = await import('@zumer/snapdom')
      const capture = await snapdom(target as HTMLElement, {
        width: clampWidth(args.width),
        dpr: 1,
        backgroundColor: '#ffffff',
        // 截图工具自己的预览、临时浮层不该进画面
        exclude: '[data-snapshot-ignore]',
        excludeMode: 'remove',
      })

      const canvas = await capture.toCanvas()
      const dataUrl = canvas.toDataURL('image/jpeg', QUALITY)

      const image: AgentImage = {
        name: `screenshot-${timestampSlug()}.jpg`,
        mediaType: 'image/jpeg',
        dataUrl,
        size: base64Bytes(dataUrl),
      }

      const note = typeof args.note === 'string' && args.note.trim() ? ` (${args.note.trim()})` : ''

      return {
        content: `Captured ${canvas.width}x${canvas.height}px of ${selector || 'the app view'}${note}.`,
        images: [image],
      }
    },
  }
}

function clampWidth(value: unknown): number {
  if (typeof value !== 'number' || !Number.isFinite(value)) return MAX_WIDTH

  return Math.min(MAX_WIDTH, Math.max(320, Math.round(value)))
}
