/**
 * 插件日志契约：
 * Node 插件严禁在 .cjs 中使用 console.log()（会污染 Stdio / IPC 数据流），
 * 所有日志必须通过 context.logger 输出（底层强制走 console.error）。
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
  /** Node 插件可选：当前激活项目的工作区路径 */
  readonly workspaceDir?: string
  /** Browser 插件可选：获取当前页面根 DOM 元素 */
  readonly getRootElement?: () => Element | null | undefined
  /** 获取同渲染进程微应用暴露的能力实例（Node 隔离进程中返回 undefined） */
  getCapability<T = unknown>(capabilityId: string): T | undefined
}

/**
 * 默认安全日志器：所有级别一律走 console.error (stderr)，绝不向 stdout 写任何字节。
 */
export function createStderrLogger(scope: string): ToolLogger {
  const write = (level: string, message: string, meta?: unknown) => {
    const prefix = `[${scope}][${level}] ${message}`
    if (meta !== undefined) {
      console.error(prefix, meta)
    } else {
      console.error(prefix)
    }
  }

  return {
    debug: (message, meta) => write('DEBUG', message, meta),
    info: (message, meta) => write('INFO', message, meta),
    warn: (message, meta) => write('WARN', message, meta),
    error: (message, meta) => write('ERROR', message, meta),
  }
}
