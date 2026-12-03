import type { ChatAttachmentDto } from './attachment'
import type { ChatTraceStepDto, ChatUsage } from './chatStreamEvent'

/** 与 MafService.Application.Boundaries.Conversations.ConversationReadModel 对应 */
export interface ConversationDto {
  id: string
  title: string
  /** 后端已按「置顶优先、再按 updatedAt 倒序」排好，前端不再重排 */
  isPinned: boolean
  agentId: string
  userId: string | null
  tenantId: string | null
  modelId: string
  lastSequence: number
  status: number
  createdAt: string
  updatedAt: string
}

/** 与 MafService.WebApi.Hubs.ConversationMessageDto 对应 */
export interface ConversationMessageDto {
  id: string
  sequence: number
  role: string
  text: string
  /** 这条消息带的图片元信息；老数据没有，`dataUrl` 也为空（字节不落库） */
  attachments?: ChatAttachmentDto[] | null
  /** 该轮的 agent trace，老数据没有 */
  steps?: ChatTraceStepDto[] | null
  /** 该轮的模型用量，老数据没有 */
  usage?: ChatUsage | null
  createdAt: string
}
