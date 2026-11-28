/** 与 MafService.Application.Boundaries.Conversations.ConversationReadModel 对应 */
export interface ConversationDto {
  id: string
  title: string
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
  createdAt: string
}
