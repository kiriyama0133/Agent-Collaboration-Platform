import type { MafMcpTransport } from '@agent/platform'

export interface McpServerPreset {
  id: string
  name: string
  description: string
  transport: MafMcpTransport
  command?: string
  args?: string[]
  env?: Record<string, string>
  endpoint?: string
  headers?: Record<string, string>
  builtin?: boolean
}
