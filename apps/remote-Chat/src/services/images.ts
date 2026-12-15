import type { ChatAttachmentDto } from '@kiriyama-agent/remote-sdk'

/** 单条消息最多 4 张图片，与原生运行时 ChatAttachment.MaxPerMessage 对齐 */
export const MAX_ATTACHMENTS = 4

const MAX_EDGE = 1600
const QUALITY = 0.86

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
    if (!context) throw new Error('无法创建图片画布')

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

export function base64Bytes(dataUrl: string): number {
  const comma = dataUrl.indexOf(',')
  if (comma < 0) return 0
  return Math.round(((dataUrl.length - comma - 1) * 3) / 4)
}

function pad(value: number): string {
  return String(value).padStart(2, '0')
}

export function timestampSlug(): string {
  const now = new Date()
  return `${now.getFullYear()}${pad(now.getMonth() + 1)}${pad(now.getDate())}-${pad(now.getHours())}${pad(now.getMinutes())}${pad(now.getSeconds())}`
}
