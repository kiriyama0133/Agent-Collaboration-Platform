import { spawn } from 'node:child_process'

export interface ProcessOptions {
  file: string
  args: string[]
  cwd: string
  timeoutMs: number
  /** 单段输出上限：一条 rg 能吐出几十万字符，不截断会把 IPC 和模型上下文一起打爆 */
  maxOutputChars: number
  /** 边跑边吐给界面的伪终端；累计超过上限就不再推，免得一条 ls -R 灌穿渲染进程 */
  onChunk?: (stream: 'stdout' | 'stderr', chunk: string) => void
}

export interface ProcessOutcome {
  exitCode: number
  stdout: string
  stderr: string
  timedOut: boolean
  elapsedMs: number
}

/** ENOENT 就是"这条壳没装"，调用方据此往下换一条；其他启动错误照抛 */
export function isMissingExecutable(error: unknown): boolean {
  return (error as NodeJS.ErrnoException | null)?.code === 'ENOENT'
}

export function runProcess(options: ProcessOptions): Promise<ProcessOutcome> {
  return new Promise((resolve, reject) => {
    const started = Date.now()
    const child = spawn(options.file, options.args, { cwd: options.cwd, windowsHide: true, shell: false })

    let stdout = ''
    let stderr = ''
    let forwarded = 0
    let timedOut = false
    let settled = false
    let hardTimer: NodeJS.Timeout | undefined

    const forward = (stream: 'stdout' | 'stderr', chunk: string) => {
      if (!options.onChunk || forwarded >= options.maxOutputChars) return

      forwarded += chunk.length
      options.onChunk(stream, chunk)
    }

    const finish = (exitCode: number) => {
      if (settled) return
      settled = true
      clearTimeout(timer)
      if (hardTimer) clearTimeout(hardTimer)

      resolve({
        exitCode,
        stdout: clip(stdout, options.maxOutputChars),
        stderr: clip(stderr, options.maxOutputChars),
        timedOut,
        elapsedMs: Date.now() - started,
      })
    }

    const timer = setTimeout(() => {
      timedOut = true
      child.kill()
      // 孙进程可能还活着并占着管道，close 永远不来；给 2 秒硬收尾
      hardTimer = setTimeout(() => finish(-1), 2_000)
    }, options.timeoutMs)

    child.stdout?.on('data', (chunk: Buffer) => {
      const text = chunk.toString()
      if (stdout.length < options.maxOutputChars) stdout += text
      forward('stdout', text)
    })
    child.stderr?.on('data', (chunk: Buffer) => {
      const text = chunk.toString()
      if (stderr.length < options.maxOutputChars) stderr += text
      forward('stderr', text)
    })

    child.once('error', (error) => {
      if (settled) return
      settled = true
      clearTimeout(timer)
      if (hardTimer) clearTimeout(hardTimer)
      reject(error)
    })

    child.once('close', (code: number | null) => finish(code ?? -1))
  })
}

function clip(text: string, max: number): string {
  if (text.length <= max) return text

  return `${text.slice(0, max)}\n…[truncated ${text.length - max} chars]`
}
