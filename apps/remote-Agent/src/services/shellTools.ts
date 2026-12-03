import type {
  RunCommandRequest,
  RunCommandResult,
  RunSshRequest,
  RunSshResult,
  ShellLimits,
  ShellResult,
  ShellTransport,
} from '@agent/platform'
import type { AgentTool } from '@agent/fs/tools'

/** 命令能在项目里留下任意文件，UI 收到它的结果要整棵树重读 */
export const COMMAND_TOOL_NAME = 'run_command'

/**
 * 终端记录口。工具只管"跑了什么、结果如何"，怎么显示是 store 的事：
 * 记录下来的东西要能经受面板开关、组件卸载，所以不放在调用链上。
 */
export interface TerminalRecorder {
  begin(input: { command: string; cwd?: string; shell?: string }): string
  finish(id: string, result: RunCommandResult | RunSshResult): void
  fail(id: string, message: string): void
}

/**
 * 命令类工具是纯伪工具：声明上报给后端进 prompt，执行留在本机主进程。
 * web 端拿不到 `shell` 通道，这些工具就根本不会出现——模型看不见不存在的能力。
 *
 * 超时边界来自设置面板，所以要进声明文案：模型按 60 秒规划、实际被 30 秒砍掉，
 * 它没有任何线索能想明白为什么。
 */
export function createShellTools(
  shell: ShellTransport,
  projectId: () => string | undefined,
  limits: ShellLimits,
  terminal?: TerminalRecorder
): AgentTool[] {
  // 项目根由后端会话决定，工具参数里不能出现真实磁盘路径
  function project(): string {
    const id = projectId()
    if (!id) throw new Error('没有打开的 agent 项目')

    return id
  }

  /** 跑一条命令并把这一段记进伪终端；失败也留下来，那才是最需要看的 */
  async function record<T extends RunCommandResult | RunSshResult>(
    input: { command: string; cwd?: string; shell?: string },
    run: (sessionId: string | undefined) => Promise<ShellResult>
  ): Promise<T> {
    const sessionId = terminal?.begin(input)

    try {
      const result = await send<T>(run(sessionId))
      if (sessionId) terminal?.finish(sessionId, result)

      return result
    } catch (error) {
      if (sessionId) terminal?.fail(sessionId, error instanceof Error ? error.message : String(error))
      throw error
    }
  }

  return [
    {
      definition: runCommandDefinition(limits),
      async execute(args) {
        const request = readCommandArgs(args)

        return record<RunCommandResult>(
          { command: request.command, cwd: request.cwd, shell: request.shell },
          (sessionId) => shell({ method: 'run', projectId: project(), request: { ...request, sessionId } })
        ).then(formatCommand)
      },
    },
    {
      definition: runSshDefinition(limits),
      async execute(args) {
        const request = readSshArgs(args)

        return record<RunSshResult>(
          { command: `ssh ${request.host} ${request.command}`.trim(), cwd: undefined, shell: 'ssh' },
          (sessionId) => shell({ method: 'ssh', projectId: project(), request: { ...request, sessionId } })
        ).then(formatExit)
      },
    },
  ]
}

/** 失败就把错误码翻成异常文案：`runTool` 会把它当成 failed=true 的工具结果回给模型 */
async function send<T>(result: Promise<ShellResult>): Promise<T> {
  const resolved = await result
  if (!resolved.ok) throw new Error(resolved.error.message)

  return resolved.value as T
}

const runCommandDefinition = (limits: ShellLimits) =>
  ({
    name: COMMAND_TOOL_NAME,
    description:
      'Run a shell command on the user machine, inside the open project folder. ' +
      'Use it for builds, tests, git, package managers and other CLI tasks. ' +
      'Returns the shell that actually ran, the exit code and stdout/stderr. ' +
      'If the requested shell is missing it falls back automatically (Windows: powershell → cmd; others: bash → sh).',
    parameters: {
      type: 'object',
      properties: {
        command: { type: 'string', description: 'Command line to execute.' },
        shell: {
          type: 'string',
          enum: ['auto', 'powershell', 'cmd', 'bash', 'sh'],
          description:
            'Which shell to use. Defaults to auto: powershell on Windows, bash elsewhere. ' +
            'Use cmd only when the command needs Windows batch semantics.',
        },
        cwd: {
          type: 'string',
          description: 'Working directory relative to the project root, e.g. "/src". Defaults to the root.',
        },
        timeout_seconds: {
          type: 'number',
          description: `Kill the command after this many seconds. Defaults to ${limits.defaultTimeoutSeconds}, max ${limits.maxTimeoutSeconds}.`,
        },
      },
      required: ['command'],
      additionalProperties: false,
    },
  }) as const

const runSshDefinition = (limits: ShellLimits) =>
  ({
    name: 'run_ssh',
    description:
      'Run one command on a remote host over ssh (non-interactive, key-based only). ' +
      'Returns the exit code and stdout/stderr. Password prompts are disabled, so the local ssh client ' +
      'must already be able to authenticate (ssh-agent or a key file).',
    parameters: {
      type: 'object',
      properties: {
        host: { type: 'string', description: 'Hostname or IP address.' },
        command: { type: 'string', description: 'Command to run on the remote host.' },
        user: { type: 'string', description: 'Login user. Defaults to the ssh config or the current user.' },
        port: { type: 'number', description: 'SSH port. Defaults to 22.' },
        identity_file: {
          type: 'string',
          description:
            'Private key path relative to the project root, e.g. "/.ssh/deploy_key". Omit to use ssh-agent or default keys.',
        },
        timeout_seconds: {
          type: 'number',
          description: `Kill the command after this many seconds. Defaults to ${limits.defaultTimeoutSeconds}, max ${limits.maxTimeoutSeconds}.`,
        },
      },
      required: ['host', 'command'],
      additionalProperties: false,
    },
  }) as const

function readCommandArgs(args: Record<string, unknown>): RunCommandRequest {
  return {
    command: String(args.command ?? ''),
    shell: isShellSelection(args.shell) ? args.shell : 'auto',
    cwd: typeof args.cwd === 'string' ? args.cwd : undefined,
    timeoutMs: secondsToMs(args.timeout_seconds),
  }
}

function readSshArgs(args: Record<string, unknown>): RunSshRequest {
  return {
    host: String(args.host ?? ''),
    command: String(args.command ?? ''),
    user: typeof args.user === 'string' ? args.user : undefined,
    port: typeof args.port === 'number' ? args.port : undefined,
    identityFile: typeof args.identity_file === 'string' ? args.identity_file : undefined,
    timeoutMs: secondsToMs(args.timeout_seconds),
  }
}

function isShellSelection(value: unknown): value is RunCommandRequest['shell'] {
  return value === 'auto' || value === 'powershell' || value === 'cmd' || value === 'bash' || value === 'sh'
}

/** 秒是模型更愿意写的单位；毫秒只活在端口契约里 */
function secondsToMs(value: unknown): number | undefined {
  return typeof value === 'number' && Number.isFinite(value) ? Math.round(value * 1000) : undefined
}

function formatCommand(result: RunCommandResult): string {
  const header = [
    `shell=${result.shell}`,
    result.degraded ? '(requested shell unavailable, fell back)' : '',
    `exit=${result.exitCode}`,
    `${result.elapsedMs}ms`,
    result.timedOut ? 'timed out and was killed' : '',
  ]
    .filter(Boolean)
    .join(' ')

  return join(header, result.stdout, result.stderr)
}

function formatExit(result: RunSshResult): string {
  const header = [`exit=${result.exitCode}`, `${result.elapsedMs}ms`, result.timedOut ? 'timed out and was killed' : '']
    .filter(Boolean)
    .join(' ')

  return join(header, result.stdout, result.stderr)
}

function join(header: string, stdout: string, stderr: string): string {
  const sections = [header]

  if (stdout.trim()) sections.push(`stdout:\n${stdout.trimEnd()}`)
  if (stderr.trim()) sections.push(`stderr:\n${stderr.trimEnd()}`)
  if (sections.length === 1) sections.push('(no output)')

  return sections.join('\n\n')
}
