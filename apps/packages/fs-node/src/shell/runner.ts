import { stat } from 'node:fs/promises'
import type {
  RunCommandRequest,
  RunCommandResult,
  RunSshRequest,
  RunSshResult,
  ShellKind,
  ShellLimits,
  ShellOutputEvent,
  ShellSelection,
} from '@agent/platform'
import type { ProjectDirectoryResolver } from '../backend'
import { resolveInside, rootPath } from '../paths'
import { ShellError } from './errors'
import { isMissingExecutable, runProcess } from './process'
import { shellChain, shellSpec } from './shells'

export interface ShellRunnerOptions {
  /** 与文件系统共用同一份项目目录解析：命令的工作目录必须和用户看到的项目根一致 */
  resolveProject: ProjectDirectoryResolver
  /**
   * 每次执行都现取：设置在设置面板里改完就立刻生效，不用重启，
   * 也不用在这里缓存一份可能过期的副本。
   */
  limits: () => ShellLimits
  /** 实时输出。命令可能跑几十秒，界面要能看到进度而不是等一个最终结果 */
  onOutput?: (event: ShellOutputEvent) => void
}

export interface ShellRunner {
  run(projectId: string, request: RunCommandRequest): Promise<RunCommandResult>
  ssh(projectId: string, request: RunSshRequest): Promise<RunSshResult>
}

export function createShellRunner(options: ShellRunnerOptions): ShellRunner {
  async function projectRoot(projectId: string): Promise<string> {
    const directory = await options.resolveProject(projectId)
    if (!directory) throw new ShellError('project_not_found', `项目不存在或目录已被移除：${projectId}`)

    return rootPath(directory)
  }

  async function workingDirectory(projectId: string, cwd: string | undefined): Promise<string> {
    const root = await projectRoot(projectId)
    const target = resolveInside(root, cwd ?? '/')
    const info = await stat(target).catch(() => null)

    if (!info?.isDirectory()) throw new ShellError('invalid_request', `工作目录不存在：${cwd}`)

    return target
  }

  /** 没有 sessionId 或没接输出通道就不推流：调用方可能只是想知道结果 */
  function chunkSink(sessionId: string | undefined) {
    const emit = options.onOutput
    if (!emit || !sessionId) return undefined

    return (stream: 'stdout' | 'stderr', chunk: string) => emit({ sessionId, stream, chunk })
  }

  return {
    async run(projectId, request) {
      if (!request.command.trim()) throw new ShellError('invalid_request', 'command 不能为空')

      const limits = options.limits()
      const cwd = await workingDirectory(projectId, request.cwd)
      const wanted = request.shell ?? 'auto'

      return attempt(candidates(wanted), {
        command: request.command,
        cwd,
        timeoutMs: timeoutFor(request.timeoutMs, limits),
        maxOutputChars: limits.maxOutputChars,
        wanted,
        onChunk: chunkSink(request.sessionId),
      })
    },

    async ssh(projectId, request) {
      if (!request.host.trim()) throw new ShellError('invalid_request', 'host 不能为空')
      if (!request.command.trim()) throw new ShellError('invalid_request', 'command 不能为空')

      const limits = options.limits()
      const cwd = await workingDirectory(projectId, undefined)
      const timeoutMs = timeoutFor(request.timeoutMs, limits)
      const port = request.port ?? 22

      const args = [
        // BatchMode 关掉一切交互：没有密钥就直接失败，否则进程会卡在密码提示上等到超时
        '-o', 'BatchMode=yes',
        '-o', 'StrictHostKeyChecking=accept-new',
        '-o', `ConnectTimeout=${Math.max(1, Math.ceil(timeoutMs / 1000))}`,
        '-p', String(port),
      ]

      if (request.identityFile) args.push('-i', resolveInside(cwd, request.identityFile))

      // 命令作为单个参数跟在目的地址后面：ssh 会把它整串交给远端 shell，不需要再加 -- 分隔
      args.push(request.user ? `${request.user}@${request.host}` : request.host, request.command)

      try {
        const outcome = await runProcess({
          file: 'ssh',
          args,
          cwd,
          timeoutMs,
          maxOutputChars: limits.maxOutputChars,
          onChunk: chunkSink(request.sessionId),
        })

        return {
          exitCode: outcome.exitCode,
          stdout: outcome.stdout,
          stderr: outcome.stderr,
          timedOut: outcome.timedOut,
          elapsedMs: outcome.elapsedMs,
        }
      } catch (error) {
        if (isMissingExecutable(error)) {
          throw new ShellError('ssh_unavailable', '本机没有 ssh 客户端：Windows 可在「可选功能」里安装 OpenSSH 客户端')
        }

        throw new ShellError('spawn_failed', error instanceof Error ? error.message : String(error))
      }
    },
  }
}

/** 秒只活在设置面板里，这里统一换成毫秒；越界值夹到 [1s, 上限]，不报错 */
function timeoutFor(value: number | undefined, limits: ShellLimits): number {
  const fallback = limits.defaultTimeoutSeconds * 1_000
  if (!value || !Number.isFinite(value)) return fallback

  return Math.min(Math.max(value, 1_000), limits.maxTimeoutSeconds * 1_000)
}

interface Candidate {
  kind: ShellKind
  file: string
}

interface AttemptContext {
  command: string
  cwd: string
  timeoutMs: number
  maxOutputChars: number
  wanted: ShellSelection
  onChunk?: (stream: 'stdout' | 'stderr', chunk: string) => void
}

function candidates(selection: ShellSelection): Candidate[] {
  return shellChain(selection).flatMap((kind) => shellSpec(kind).files.map((file) => ({ kind, file })))
}

/**
 * 逐个候选试，只有"可执行文件不存在"才换下一个：
 * 装着但跑失败（权限、脚本策略）属于命令本身的问题，换壳只会给模型两个不同的失败。
 */
async function attempt(list: Candidate[], context: AttemptContext): Promise<RunCommandResult> {
  const [next, ...rest] = list
  if (!next) {
    throw new ShellError('shell_unavailable', `找不到可用的 shell：依次试过 ${list.map((item) => item.file).join(' / ')}`)
  }

  try {
    const outcome = await runProcess({
      file: next.file,
      args: shellSpec(next.kind).args(context.command),
      cwd: context.cwd,
      timeoutMs: context.timeoutMs,
      maxOutputChars: context.maxOutputChars,
      onChunk: context.onChunk,
    })

    return {
      shell: next.kind,
      // 请求的是 auto 时本来就要挑，不算退化；只有指定了壳却换了别的才提示
      degraded: context.wanted !== 'auto' && context.wanted !== next.kind,
      ...outcome,
    }
  } catch (error) {
    if (!isMissingExecutable(error)) {
      throw new ShellError('spawn_failed', error instanceof Error ? error.message : String(error))
    }

    return attempt(rest, context)
  }
}
