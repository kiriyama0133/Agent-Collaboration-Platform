import { mkdtemp, mkdir, writeFile } from 'node:fs/promises'
import { tmpdir } from 'node:os'
import { join } from 'node:path'
import { clampShellLimits, DEFAULT_SHELL_LIMITS, type ShellLimits } from '@agent/platform'
import { createShellRunner } from '../../apps/packages/fs-node/src/shell/runner'
import { handleShellRequest } from '../../apps/packages/fs-node/src/shell/handler'

async function main(): Promise<void> {
  const root = await mkdtemp(join(tmpdir(), 'agent-shell-'))
  await mkdir(join(root, 'sub'), { recursive: true })
  await writeFile(join(root, 'note.txt'), 'hello', 'utf8')

  // 可变一份，用来验证"设置改了，下一次执行就跟着变"
  let limits: ShellLimits = DEFAULT_SHELL_LIMITS
  const runner = createShellRunner({
    resolveProject: (id) => (id === 'p1' ? root : null),
    limits: () => limits,
  })
  const lines: string[] = []

  const auto = await runner.run('p1', { command: 'echo hi' })
  lines.push(`auto: shell=${auto.shell} exit=${auto.exitCode} out=${JSON.stringify(auto.stdout.trim())} degraded=${auto.degraded}`)

  const inSub = await runner.run('p1', { command: 'pwd', cwd: '/sub', shell: 'sh' })
  lines.push(`cwd: exit=${inSub.exitCode} under-sub=${inSub.stdout.trim().endsWith('sub')}`)

  const exitCode = await runner.run('p1', { command: 'exit 3', shell: 'sh' })
  lines.push(`exit-code: ${exitCode.exitCode}`)

  const degraded = await runner.run('p1', { command: 'echo x', shell: 'cmd' })
  lines.push(`degraded-from-cmd: shell=${degraded.shell} degraded=${degraded.degraded} exit=${degraded.exitCode}`)

  const timeout = await runner.run('p1', {
    command: 'sh -c "sleep 5"',
    shell: 'sh',
    timeoutMs: 1000,
  })
  lines.push(`timeout: timedOut=${timeout.timedOut} exit=${timeout.exitCode}`)

  // 设置改为 2 秒上限：模型不带 timeout_seconds 时应该被默认值砍掉，而不是等 60 秒
  limits = { defaultTimeoutSeconds: 2, maxTimeoutSeconds: 2, maxOutputChars: 32_000 }
  const shortened = await runner.run('p1', { command: 'sh -c "sleep 5"', shell: 'sh' })
  // 超时后还要等 2 秒硬收尾（孙进程占着管道），所以只断言"没等满 5 秒"
  lines.push(`limits-default-timeout: timedOut=${shortened.timedOut} under-5s=${shortened.elapsedMs < 5_000}`)

  // 上限压过模型给的 timeout_seconds：给 30 秒也只能跑 2 秒
  const capped = await runner.run('p1', {
    command: 'sh -c "sleep 5"',
    shell: 'sh',
    timeoutMs: 30_000,
  })
  lines.push(`limits-max-timeout: timedOut=${capped.timedOut}`)

  limits = { defaultTimeoutSeconds: 2, maxTimeoutSeconds: 2, maxOutputChars: 20 }
  const clipped = await runner.run('p1', { command: 'printf "%060d" 0', shell: 'sh' })
  lines.push(`limits-output: len=${clipped.stdout.length} truncated=${clipped.stdout.includes('truncated')}`)

  limits = DEFAULT_SHELL_LIMITS

  // 设置来源不可信（用户输入 + 可能被手改过的文件），越界值一律夹住
  lines.push(
    `clamp: ${JSON.stringify(
      clampShellLimits({ defaultTimeoutSeconds: 999, maxTimeoutSeconds: 20, maxOutputChars: 0 })
    )}`
  )
  lines.push(`clamp-empty: ${JSON.stringify(clampShellLimits())}`)

  const failure = await handleShellRequest(runner, {
    method: 'run',
    projectId: 'missing',
    request: { command: 'echo x' },
  })
  lines.push(`missing-project: ${failure.ok ? 'unexpected-ok' : failure.error.code}`)

  const badCwd = await handleShellRequest(runner, {
    method: 'run',
    projectId: 'p1',
    request: { command: 'echo x', cwd: '/nope' },
  })
  lines.push(`bad-cwd: ${badCwd.ok ? 'unexpected-ok' : badCwd.error.code}`)

  const badShell = await handleShellRequest(runner, {
    method: 'run',
    projectId: 'p1',
    request: { command: 'echo x', shell: 'powershell' },
  })
  lines.push(`powershell-here: ${badShell.ok ? `ok shell=${badShell.value.shell}` : badShell.error.code}`)

  const ssh = await handleShellRequest(runner, {
    method: 'ssh',
    projectId: 'p1',
    request: { host: '127.0.0.1', port: 1, command: 'echo x', timeoutMs: 3000 },
  })
  lines.push(`ssh: ${ssh.ok ? `exit=${ssh.value.exitCode} stderr=${JSON.stringify(ssh.value.stderr.slice(0, 60))}` : ssh.error.code}`)

  console.log(lines.join('\n'))
}

void main().catch((error: unknown) => {
  console.error(error)
  process.exitCode = 1
})
