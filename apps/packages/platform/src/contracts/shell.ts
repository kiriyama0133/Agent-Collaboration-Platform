/**
 * 本机命令执行数据契约与边界规则（纯模型与值校验，无桥接接口）。
 */

export type ShellKind = 'cmd' | 'powershell' | 'bash' | 'sh'

export type ShellSelection = 'auto' | ShellKind

export interface ShellOutputEvent {
  sessionId: string
  stream: 'stdout' | 'stderr'
  chunk: string
}

export interface RunCommandRequest {
  shell?: ShellSelection
  command: string
  cwd?: string
  timeoutMs?: number
  sessionId?: string
}

export interface RunCommandResult {
  shell: ShellKind
  degraded: boolean
  exitCode: number
  stdout: string
  stderr: string
  timedOut: boolean
  elapsedMs: number
}

export interface RunSshRequest {
  host: string
  command: string
  user?: string
  port?: number
  identityFile?: string
  timeoutMs?: number
  sessionId?: string
}

export interface RunSshResult {
  exitCode: number
  stdout: string
  stderr: string
  timedOut: boolean
  elapsedMs: number
}

export type ShellRequest =
  | { method: 'run'; projectId: string; request: RunCommandRequest }
  | { method: 'ssh'; projectId: string; request: RunSshRequest }

export type ShellFailureCode =
  | 'no_active_project'
  | 'project_not_found'
  | 'invalid_request'
  | 'shell_unavailable'
  | 'spawn_failed'
  | 'ssh_unavailable'
  | 'unknown'

export interface ShellFailure {
  code: ShellFailureCode
  message: string
}

export type ShellResult<T = unknown> = { ok: true; value: T } | { ok: false; error: ShellFailure }

export interface ShellLimits {
  defaultTimeoutSeconds: number
  maxTimeoutSeconds: number
  maxOutputChars: number
}

export const DEFAULT_SHELL_LIMITS: ShellLimits = {
  defaultTimeoutSeconds: 60,
  maxTimeoutSeconds: 120,
  maxOutputChars: 32_000,
}

export const SHELL_LIMITS_BOUNDS = {
  defaultTimeoutSeconds: { min: 5, max: 150 },
  maxTimeoutSeconds: { min: 10, max: 165 },
  maxOutputChars: { min: 1_000, max: 100_000 },
} as const

function clampInt(value: unknown, min: number, max: number, fallback: number): number {
  if (typeof value !== 'number' || !Number.isFinite(value)) return fallback
  return Math.min(Math.max(Math.round(value), min), max)
}

export function clampShellLimits(input?: Partial<ShellLimits> | null): ShellLimits {
  const maxTimeoutSeconds = clampInt(
    input?.maxTimeoutSeconds,
    SHELL_LIMITS_BOUNDS.maxTimeoutSeconds.min,
    SHELL_LIMITS_BOUNDS.maxTimeoutSeconds.max,
    DEFAULT_SHELL_LIMITS.maxTimeoutSeconds
  )

  return {
    defaultTimeoutSeconds: Math.min(
      clampInt(
        input?.defaultTimeoutSeconds,
        SHELL_LIMITS_BOUNDS.defaultTimeoutSeconds.min,
        SHELL_LIMITS_BOUNDS.defaultTimeoutSeconds.max,
        DEFAULT_SHELL_LIMITS.defaultTimeoutSeconds
      ),
      maxTimeoutSeconds
    ),
    maxTimeoutSeconds,
    maxOutputChars: clampInt(
      input?.maxOutputChars,
      SHELL_LIMITS_BOUNDS.maxOutputChars.min,
      SHELL_LIMITS_BOUNDS.maxOutputChars.max,
      DEFAULT_SHELL_LIMITS.maxOutputChars
    ),
  }
}
