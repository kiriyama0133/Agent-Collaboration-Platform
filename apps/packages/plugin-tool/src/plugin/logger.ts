import type { ToolLogger } from '../interfaces/context'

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
