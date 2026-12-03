import type { RunCommandResult, RunSshResult, ShellRequest, ShellResult } from '@agent/platform'
import { toShellFailure } from './errors'
import type { ShellRunner } from './runner'

/**
 * 主进程侧的唯一命令入口。接到 `ipcMain.handle('agent:shell', (_event, request) => handleShellRequest(runner, request))` 即可。
 *
 * 与文件系统一样，异常统一折成 `{ ok: false }`：IPC 抛 Error 会丢掉 code，
 * 渲染侧就只能靠字符串猜是"没装 ssh"还是"项目没了"。
 */
export async function handleShellRequest(runner: ShellRunner, request: ShellRequest): Promise<ShellResult> {
  try {
    const value: RunCommandResult | RunSshResult =
      request.method === 'run'
        ? await runner.run(request.projectId, request.request)
        : await runner.ssh(request.projectId, request.request)

    return { ok: true, value }
  } catch (error) {
    return { ok: false, error: toShellFailure(error) }
  }
}
