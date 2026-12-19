import type { ChatStreamEvent } from '@kiriyama-agent/remote-sdk'

export type DesignAgentMode = 'agent' | 'plan'

export interface DesignPlanStepDto {
  id: string
  title: string
  description: string
}

export interface DesignPlanOptionDto {
  id: string
  label: string
  description: string
  recommended?: boolean
}

export interface DesignPlanProposalDto {
  requestId: string
  title: string
  summary: string
  steps: DesignPlanStepDto[]
  question: string
  options: DesignPlanOptionDto[]
}

export interface DesignPlanDecisionDto {
  approved: boolean
  selectedOptionId?: string | null
  selectedOptionLabel?: string | null
  customInput?: string | null
}

export interface DesignPlanDecisionInput {
  requestId: string
  approved: boolean
  selectedOptionId?: string | null
  selectedOptionLabel?: string | null
  customInput?: string | null
}

export interface DesignChatStreamEvent extends ChatStreamEvent {
  plan?: DesignPlanProposalDto
  planDecision?: DesignPlanDecisionDto
}
