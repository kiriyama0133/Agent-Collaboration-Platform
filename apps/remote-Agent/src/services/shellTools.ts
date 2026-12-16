import type {
  RunCommandRequest,
  RunCommandResult,
  RunSshRequest,
  RunSshResult,
  ShellLimits,
  ShellResult,
  ShellTransport,
} from '@agent/platform'
import { definePlugin, defineTool, z, type DefinedPlugin } from '@kiriyama-agent/plugin-tool'

/** 命令能在项目里留下任意文件，UI 收到它的结果要整棵树重读 */
export const COMMAND_TOOL_NAME = 'run_command'

export interface TerminalRecorder {
  begin(input: { command: string; cwd?: string; shell?: string }): string
  finish(id: string, result: RunCommandResult | RunSshResult): void
  fail(id: string, message: string): void
}

/**
 * 桌面端本地 Shell / SSH 插件（`com.kiriyama.desktop-shell`）：
 * 仅在 `desktop` 平台注册到 `remote-agent`，所有命令通过宿主受控 `shell` 通道在当前项目根目录内执行。
 */
export function createShellPlugin(
  shell: ShellTransport,
  projectId: () => string | undefined,
  limits: ShellLimits,
  terminal?: TerminalRecorder
): DefinedPlugin {
  function project(): string {
    const id = projectId()
    if (!id) throw new Error('没有打开的 agent 项目')
    return id
  }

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

  const runCommandTool = defineTool({
    name: COMMAND_TOOL_NAME,
    description:
      'Run a shell command on the user machine, inside the open project folder. ' +
      'Use it for builds, tests, git, package managers and other CLI tasks. ' +
      'Returns the shell that actually ran, the exit code and stdout/stderr. ' +
      'If the requested shell is missing it falls back automatically (Windows: powershell → cmd; others: bash → sh).',
    parameters: z
      .object({
        command: z.string().min(1).describe('Command line to execute.'),
        shell: z
          .enum(['auto', 'powershell', 'cmd', 'bash', 'sh'])
          .optional()
          .describe(
            'Which shell to use. Defaults to auto: powershell on Windows, bash elsewhere. Use cmd only when the command needs Windows batch semantics.'
          ),
        cwd: z
          .string()
          .optional()
          .describe('Working directory relative to the project root, e.g. "/src". Defaults to the root.'),
        timeout_seconds: z
          .number()
          .positive()
          .optional()
          .describe(
            `Kill the command after this many seconds. Defaults to ${limits.defaultTimeoutSeconds}, max ${limits.maxTimeoutSeconds}.`
          ),
      })
      .strict(),
    async execute(args) {
      const request: RunCommandRequest = {
        command: args.command,
        shell: args.shell ?? 'auto',
        cwd: args.cwd,
        timeoutMs: secondsToMs(args.timeout_seconds),
      }
      const res = await record<RunCommandResult>(
        { command: request.command, cwd: request.cwd, shell: request.shell },
        (sessionId) => shell({ method: 'run', projectId: project(), request: { ...request, sessionId } })
      )
      return formatCommand(res)
    },
  })

  const runSshTool = defineTool({
    name: 'run_ssh',
    description:
      'Run one command on a remote host over ssh (non-interactive, key-based only). ' +
      'Returns the exit code and stdout/stderr. Password prompts are disabled, so the local ssh client ' +
      'must already be able to authenticate (ssh-agent or a key file).',
    parameters: z
      .object({
        host: z.string().min(1).describe('Hostname or IP address.'),
        command: z.string().min(1).describe('Command to run on the remote host.'),
        user: z
          .string()
          .optional()
          .describe('Login user. Defaults to the ssh config or the current user.'),
        port: z.number().int().positive().optional().describe('SSH port. Defaults to 22.'),
        identity_file: z
          .string()
          .optional()
          .describe(
            'Private key path relative to the project root, e.g. "/.ssh/deploy_key". Omit to use ssh-agent or default keys.'
          ),
        timeout_seconds: z
          .number()
          .positive()
          .optional()
          .describe(
            `Kill the command after this many seconds. Defaults to ${limits.defaultTimeoutSeconds}, max ${limits.maxTimeoutSeconds}.`
          ),
      })
      .strict(),
    async execute(args) {
      const request: RunSshRequest = {
        host: args.host,
        command: args.command,
        user: args.user,
        port: args.port,
        identityFile: args.identity_file,
        timeoutMs: secondsToMs(args.timeout_seconds),
      }
      const res = await record<RunSshResult>(
        { command: `ssh ${request.host} ${request.command}`.trim(), cwd: undefined, shell: 'ssh' },
        (sessionId) => shell({ method: 'ssh', projectId: project(), request: { ...request, sessionId } })
      )
      return formatExit(res)
    },
  })

  return definePlugin({
    manifest: {
      id: 'com.kiriyama.desktop-shell',
      name: 'Desktop Workspace Shell',
      version: '1.0.0',
      description: 'Execute sandboxed shell and SSH commands inside the active Agent workspace.',
      author: 'Kiriyama Agent',
      runtime: 'browser',
      platforms: ['desktop'],
      appIds: ['remote-agent'],
      config: [],
    },
    tools: [runCommandTool, runSshTool],
  })
}

async function send<T>(result: Promise<ShellResult>): Promise<T> {
  const resolved = await result
  if (!resolved.ok) throw new Error(resolved.error.message)
  return resolved.value as T
}

function secondsToMs(value: number | undefined): number | undefined {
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

  return joinOutput(header, result.stdout, result.stderr)
}

function formatExit(result: RunSshResult): string {
  const header = [
    `exit=${result.exitCode}`,
    `${result.elapsedMs}ms`,
    result.timedOut ? 'timed out and was killed' : '',
  ]
    .filter(Boolean)
    .join(' ')

  return joinOutput(header, result.stdout, result.stderr)
}

function joinOutput(header: string, stdout: string, stderr: string): string {
  const sections = [header]
  if (stdout.trim()) sections.push(`stdout:\n${stdout.trimEnd()}`)
  if (stderr.trim()) sections.push(`stderr:\n${stderr.trimEnd()}`)
  if (sections.length === 1) sections.push('(no output)')
  return sections.join('\n\n')
}
