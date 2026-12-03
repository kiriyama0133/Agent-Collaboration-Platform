/**
 * 命令执行端口。桌面端由主进程 spawn 真实进程，web 端没有这个能力——
 * 所以渲染侧只在桥真的提供 `shell` 时才把工具声明上报给后端，
 * 模型看不到不存在的工具，这是最省事也最诚实的退化。
 */

/** 能跑命令的四种壳。`auto` 表示让本机按可用性挑，不在这个联合里 */
export type ShellKind = 'cmd' | 'powershell' | 'bash' | 'sh'

export type ShellSelection = 'auto' | ShellKind

/**
 * 一边跑一边推给渲染进程的输出。命令在主进程里执行，渲染进程只能靠这条通道看到进度；
 * `sessionId` 由渲染进程生成并随请求带下去，一条命令一个 id。
 */
export interface ShellOutputEvent {
  sessionId: string
  stream: 'stdout' | 'stderr'
  chunk: string
}

export interface RunCommandRequest {
  /** 省略或 auto：Windows 挑 powershell，其他平台挑 bash，挑不到继续往下退 */
  shell?: ShellSelection
  command: string
  /** 项目内的相对目录，`/` 或省略表示项目根 */
  cwd?: string
  timeoutMs?: number
  /** 实时输出用；不传就不推流 */
  sessionId?: string
}

export interface RunCommandResult {
  /** 实际执行的壳，可能和请求的不一样 */
  shell: ShellKind
  /** 请求的壳用不了、换了一条能用的 */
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
  /** 私钥路径，相对项目根；不给就走 ssh-agent / 默认密钥 */
  identityFile?: string
  timeoutMs?: number
  /** 实时输出用；不传就不推流 */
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

/** 传输层：桌面端是 ipcRenderer.invoke，测试里可以直接接一个内存实现 */
export type ShellTransport = {
  (request: ShellRequest): Promise<ShellResult>
  /**
   * 订阅实时输出，返回退订函数。旧版主进程没有这个方法，
   * 所以调用方必须允许它缺失——缺了只是看不到中间过程，结果照样拿得到。
   */
  onOutput?(listener: (event: ShellOutputEvent) => void): () => void
}

/**
 * 命令执行的边界。主进程是唯一执行方，所以它也是唯一权威：
 * 渲染进程改设置只是发一条"请改"的请求，真正生效的是执行前那次 clamp。
 */
export interface ShellLimits {
  /** 模型没写 timeout_seconds 时用它 */
  defaultTimeoutSeconds: number
  /** 模型写了也超不过它 */
  maxTimeoutSeconds: number
  /** stdout / stderr 各自截断到这个字符数，避免一次 ls -R 把整轮上下文吃掉 */
  maxOutputChars: number
}

export const DEFAULT_SHELL_LIMITS: ShellLimits = {
  defaultTimeoutSeconds: 60,
  maxTimeoutSeconds: 120,
  maxOutputChars: 32_000,
}

/**
 * 输入范围。maxTimeoutSeconds 卡在 165 秒：后端的客户端工具等待是 180 秒，
 * 放开到 180 以上会让命令还在正常跑就被判成失败，而那个判断在 C# 侧，前端改不了。
 */
export const SHELL_LIMITS_BOUNDS = {
  defaultTimeoutSeconds: { min: 5, max: 150 },
  maxTimeoutSeconds: { min: 10, max: 165 },
  maxOutputChars: { min: 1_000, max: 100_000 },
} as const

function clampInt(value: unknown, min: number, max: number, fallback: number): number {
  if (typeof value !== 'number' || !Number.isFinite(value)) return fallback

  return Math.min(Math.max(Math.round(value), min), max)
}

/** 越界值一律夹到范围内而不是报错：设置来自用户输入和一份可能被手改过的磁盘文件 */
export function clampShellLimits(input?: Partial<ShellLimits> | null): ShellLimits {
  const maxTimeoutSeconds = clampInt(
    input?.maxTimeoutSeconds,
    SHELL_LIMITS_BOUNDS.maxTimeoutSeconds.min,
    SHELL_LIMITS_BOUNDS.maxTimeoutSeconds.max,
    DEFAULT_SHELL_LIMITS.maxTimeoutSeconds
  )

  return {
    // 默认值不能大于上限，否则"不填就用默认"会直接顶到 clamp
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
