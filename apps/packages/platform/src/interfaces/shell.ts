import type { ShellOutputEvent, ShellRequest, ShellResult } from '../contracts/shell'

/** 本机命令执行传输端口：桌面端对接 ipcRenderer.invoke，测试可注入内存实现 */
export type ShellTransport = {
  (request: ShellRequest): Promise<ShellResult>
  onOutput?(listener: (event: ShellOutputEvent) => void): () => void
}
