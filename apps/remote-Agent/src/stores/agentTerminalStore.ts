import { computed, ref } from 'vue'
import { defineStore } from 'pinia'
import {
  hasDesktopBridge,
  type RunCommandResult,
  type RunSshResult,
  type ShellOutputEvent,
} from '@agent/platform'

/** 只留最近这些条：命令日志是"现在发生了什么"，不是审计记录 */
const MAX_SESSIONS = 20

/** 单条会话保留的字符数，超了从头丢。主进程也会在同样的上限处停止推流 */
const MAX_CHARS = 120_000

/** 命令输出里的颜色与光标控制。不去掉的话 `pnpm dev` 的日志会变成一地 `[32m` */
// eslint-disable-next-line no-control-regex -- 终端转义序列本来就从 ESC(0x1B) 起头
const ANSI_PATTERN = /\u001b\[[0-9;?]*[ -/]*[@-~]/g

/** 超长就从头丢：刚打出来的行比开头的 banner 有用 */
function clip(text: string): string {
  return text.length <= MAX_CHARS ? text : text.slice(text.length - MAX_CHARS)
}

export type TerminalStatus = 'running' | 'succeeded' | 'failed'

export interface TerminalSession {
  id: string
  command: string
  /** 模型请求的壳（`auto` 也算），实际跑的是哪个由结果回填 */
  requestedShell: string
  shell?: string
  degraded?: boolean
  cwd: string
  status: TerminalStatus
  exitCode?: number
  timedOut?: boolean
  startedAt: number
  elapsedMs?: number
  output: string
  /** 主进程那边已经截断过输出 */
  truncated: boolean
  /** 面板关着的时候又来了一段输出 */
  unread: boolean
}

/**
 * 伪终端记录。命令在主进程里跑，这里只负责收：一条命令一个会话，
 * 实时输出按 `sessionId` 归位，跑完补上退出码与耗时。
 * 面板可以随便开关——记录在 store 里，不跟着组件卸载。
 */
export const useAgentTerminalStore = defineStore('remote-agent-terminal', () => {
  const sessions = ref<TerminalSession[]>([])
  const visible = ref(false)

  let unsubscribe: (() => void) | undefined

  const running = computed(() => sessions.value.filter((session) => session.status === 'running').length)
  const hasAny = computed(() => sessions.value.length > 0)

  function find(id: string): TerminalSession | undefined {
    return sessions.value.find((session) => session.id === id)
  }

  /** 主进程的推流只订一次；没有 `onOutput` 的旧版本就一直只有最终结果 */
  function subscribe() {
    if (unsubscribe || !hasDesktopBridge()) return

    const shell = window.agentBridge?.shell
    if (!shell?.onOutput) return

    unsubscribe = shell.onOutput(append)
  }

  function append(event: ShellOutputEvent) {
    const session = find(event.sessionId)
    if (!session) return

    const next = session.output + event.chunk.replace(ANSI_PATTERN, '')
    session.truncated ||= next.length > MAX_CHARS
    session.output = clip(next)
    if (!visible.value) session.unread = true
  }

  function begin(input: { command: string; cwd?: string; shell?: string }): string {
    subscribe()

    const id = crypto.randomUUID()
    sessions.value.push({
      id,
      command: input.command,
      requestedShell: input.shell ?? 'auto',
      cwd: input.cwd ?? '/',
      status: 'running',
      startedAt: Date.now(),
      output: '',
      truncated: false,
      unread: !visible.value,
    })

    // 超出上限就从最老的开始丢：正在跑的永远留在列表里
    if (sessions.value.length > MAX_SESSIONS) sessions.value.splice(0, sessions.value.length - MAX_SESSIONS)

    return id
  }

  function finish(id: string, result: RunCommandResult | RunSshResult) {
    const session = find(id)
    if (!session) return

    session.status = result.exitCode === 0 && !result.timedOut ? 'succeeded' : 'failed'
    session.exitCode = result.exitCode
    session.timedOut = result.timedOut
    session.elapsedMs = result.elapsedMs

    if ('shell' in result) {
      session.shell = result.shell
      session.degraded = result.degraded
    }

    // 流里没订上（旧版本主进程）时，至少把最终结果补进去
    if (!session.output.trim()) {
      const text = [result.stdout, result.stderr].filter((part) => part.trim()).join('\n')
      session.output = clip(text.replace(ANSI_PATTERN, ''))
    }
  }

  function fail(id: string, message: string) {
    const session = find(id)
    if (!session) return

    session.status = 'failed'
    session.output = clip(`${session.output}${session.output ? '\n' : ''}${message}`)
  }

  function clear() {
    sessions.value = []
  }

  function setVisible(value: boolean) {
    visible.value = value
    if (!value) return

    for (const session of sessions.value) session.unread = false
  }

  return { sessions, visible, running, hasAny, begin, finish, fail, clear, append, setVisible }
})
