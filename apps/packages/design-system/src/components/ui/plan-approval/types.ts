export interface PlanApprovalStep {
  id: string
  title: string
  description: string
}

export interface PlanApprovalOption {
  id: string
  label: string
  description: string
  recommended?: boolean
}

export interface PlanApprovalProposal {
  requestId: string
  title: string
  summary: string
  steps: PlanApprovalStep[]
  question: string
  options: PlanApprovalOption[]
}

export interface PlanApprovalDecision {
  approved: boolean
  selectedOptionId?: string | null
  selectedOptionLabel?: string | null
  customInput?: string | null
}
