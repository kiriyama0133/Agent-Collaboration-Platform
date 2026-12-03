/**
 * 随一条消息发送的图片。`dataUrl` 是 `data:image/png;base64,...`，
 * 后端只在内存里把它转成模型的 image content，不落库字节（落库只记 name / mediaType / size）。
 */
export interface ChatAttachmentDto {
  name: string
  /** image/png | image/jpeg | image/webp */
  mediaType: string
  dataUrl: string
  /** 原始字节数，仅用于展示；不从 base64 反推 */
  size: number
}
