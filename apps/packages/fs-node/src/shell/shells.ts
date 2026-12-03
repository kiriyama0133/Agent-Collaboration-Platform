import type { ShellKind, ShellSelection } from '@agent/platform'

interface ShellSpec {
  /** 同名能力可能有多个可执行文件（powershell / pwsh），按顺序试 */
  files: string[]
  args(command: string): string[]
}

const isWindows = process.platform === 'win32'

const SHELLS: Record<ShellKind, ShellSpec> = {
  powershell: {
    files: isWindows ? ['powershell.exe', 'pwsh'] : ['pwsh', 'powershell'],
    args: (command) => ['-NoLogo', '-NoProfile', '-NonInteractive', '-ExecutionPolicy', 'Bypass', '-Command', command],
  },
  cmd: {
    files: ['cmd.exe'],
    args: (command) => ['/d', '/s', '/c', command],
  },
  bash: {
    files: ['bash'],
    args: (command) => ['-c', command],
  },
  sh: {
    files: ['sh'],
    args: (command) => ['-c', command],
  },
}

/**
 * 退化链。请求哪条就一定先试哪条，装着但跑不动（比如 ps1 策略）不换壳——
 * 那是命令本身的问题，换壳只会让模型看到两个不同的失败。
 */
const FALLBACKS: Record<ShellKind, ShellKind[]> = {
  powershell: ['powershell', 'cmd', 'bash', 'sh'],
  cmd: ['cmd', 'powershell', 'bash', 'sh'],
  bash: ['bash', 'sh'],
  sh: ['sh', 'bash'],
}

export function shellChain(selection: ShellSelection): ShellKind[] {
  if (selection !== 'auto') return FALLBACKS[selection]

  return isWindows ? ['powershell', 'cmd', 'bash', 'sh'] : ['bash', 'sh']
}

export function shellSpec(kind: ShellKind): ShellSpec {
  return SHELLS[kind]
}
