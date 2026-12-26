export interface RemoteTaskReporter {
  reportThinking(detail?: string): void
  reportToolCall(toolName: string): void
  reportGenerating(detail?: string): void
  reportPlanWaiting(planTitle?: string): void
  reportFinished(summary?: string): void
  reportFailed(errorMessage?: string): void
  clear(): void
  dispose(): void
}
