import type { ChatAttachmentDto } from '@kiriyama-agent/remote-sdk'

/** 单条消息最多几张图。后端按同样数字校验，超了整条请求会被拒 */
export const MAX_ATTACHMENTS = 4

// 手机截图动辄 3000px，不缩既慢又白占 token；1600px 长边足够模型看清界面
const MAX_EDGE = 1600
const QUALITY = 0.86

/**
 * 把粘贴/拖入的图片文件变成可以随消息发送的附件。
 * 重新编码而不是直接读原文件：截图 PNG 常常 2~4 MB，压成 JPEG 后通常只剩十分之一。
 */
export async function fileToAttachment(file: File): Promise<ChatAttachmentDto> {
  const bitmap = await createImageBitmap(file)

  try {
    const scale = Math.min(1, MAX_EDGE / Math.max(bitmap.width, bitmap.height))
    const width = Math.max(1, Math.round(bitmap.width * scale))
    const height = Math.max(1, Math.round(bitmap.height * scale))

    const canvas = document.createElement('canvas')
    canvas.width = width
    canvas.height = height

    const context = canvas.getContext('2d')
    if (!context) throw new Error('无法创建画布')

    // 先铺白底：带透明通道的 PNG 直接编码成 JPEG 会变成一片黑
    context.fillStyle = '#ffffff'
    context.fillRect(0, 0, width, height)
    context.drawImage(bitmap, 0, 0, width, height)

    const dataUrl = canvas.toDataURL('image/jpeg', QUALITY)

    return {
      name: file.name && file.name !== 'image.png' ? file.name : `pasted-${timestampSlug()}.jpg`,
      mediaType: 'image/jpeg',
      dataUrl,
      size: base64Bytes(dataUrl),
    }
  } finally {
    bitmap.close()
  }
}

/** base64 每 4 个字符对应 3 字节，够用且不用把整串解回 Uint8Array */
export function base64Bytes(dataUrl: string): number {
  const comma = dataUrl.indexOf(',')
  if (comma < 0) return 0

  return Math.round(((dataUrl.length - comma - 1) * 3) / 4)
}

function pad(value: number): string {
  return String(value).padStart(2, '0')
}

/** 文件名用的时间戳：20261203-181500 */
export function timestampSlug(): string {
  const now = new Date()

  return `${now.getFullYear()}${pad(now.getMonth() + 1)}${pad(now.getDate())}-${pad(now.getHours())}${pad(now.getMinutes())}${pad(now.getSeconds())}`
}
