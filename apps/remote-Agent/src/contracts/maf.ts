import type { ChatStreamEvent } from '@kiriyama-agent/remote-sdk'

export type MafAgentMode = 'agent' | 'plan' | 'study'

export interface MafPlanStepDto {
  id: string
  title: string
  description: string
}

export interface MafPlanOptionDto {
  id: string
  label: string
  description: string
  recommended?: boolean
}

export interface MafPlanProposalDto {
  requestId: string
  title: string
  summary: string
  steps: MafPlanStepDto[]
  question: string
  options: MafPlanOptionDto[]
}

export interface MafPlanDecisionDto {
  approved: boolean
  selectedOptionId?: string | null
  selectedOptionLabel?: string | null
  customInput?: string | null
}

export interface MafPlanDecisionInput {
  requestId: string
  approved: boolean
  selectedOptionId?: string | null
  selectedOptionLabel?: string | null
  customInput?: string | null
}

export interface MafStudyGraphNodeDto {
  id: string
  label: string
  summary: string
  unitId?: string | null
}

export interface MafStudyGraphEdgeDto {
  from: string
  to: string
  label?: string | null
}

export interface MafStudyKnowledgeGraphDto {
  nodes: MafStudyGraphNodeDto[]
  edges: MafStudyGraphEdgeDto[]
}

export type MafStudyUnitMastery = 'not_started' | 'in_progress' | 'mastered' | 'skipped'

export interface MafStudyUnitDto {
  id: string
  concept: string
  objective: string
  prerequisites: string[]
  presentationType: string
  mastery: MafStudyUnitMastery
  weakPoints?: string | null
}

export interface MafStudyStateDto {
  learningObjective: string
  phase: 'planning' | 'learning' | 'completed'
  units: MafStudyUnitDto[]
  graph: MafStudyKnowledgeGraphDto
  currentUnitIndex: number
  currentAction: string
  lastQuestion?: string | null
  userPreference?: string | null
}

export interface MafStudyPlanProposalDto {
  requestId: string
  learningObjective: string
  summary: string
  units: MafStudyUnitDto[]
  graph: MafStudyKnowledgeGraphDto
  question: string
}

export interface MafStudyPlanDecisionDto {
  approved: boolean
  skippedUnitIds?: string[] | null
  startUnitId?: string | null
  customInput?: string | null
}

export interface MafStudyPlanDecisionInput {
  requestId: string
  approved: boolean
  skippedUnitIds?: string[] | null
  startUnitId?: string | null
  customInput?: string | null
}

export interface AgentChatStreamEvent extends ChatStreamEvent {
  plan?: MafPlanProposalDto
  planDecision?: MafPlanDecisionDto
  studyPlan?: MafStudyPlanProposalDto
  studyPlanDecision?: MafStudyPlanDecisionDto
  studyState?: MafStudyStateDto
}
