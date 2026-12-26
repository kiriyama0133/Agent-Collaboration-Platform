/**
 * 插件日志与执行上下文接口。
 */

export interface ToolLogger {
  debug(message: string, meta?: unknown): void
  info(message: string, meta?: unknown): void
  warn(message: string, meta?: unknown): void
  error(message: string, meta?: unknown): void
}

export interface ToolContext<TConfig extends Record<string, unknown> = Record<string, unknown>> {
  readonly logger: ToolLogger
  readonly config: Readonly<TConfig>
  readonly signal: AbortSignal
  readonly workspaceDir?: string
  readonly getRootElement?: () => Element | null | undefined
  getCapability<T = unknown>(capabilityId: string): T | undefined
}
