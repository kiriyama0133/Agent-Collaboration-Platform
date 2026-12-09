/**
 * 桌面端自有工具插件桥接契约（存储在主进程 SQLite `tool_plugins` 表，文件落在 userData/plugins/<id>）。
 */

import type { PackageUploadPayload } from './packageDrop'
export interface PluginToolInvokeResult {
  content: string
  change?: {
    path: string
    before: string
    after: string
  }
  images?: Array<{
    name: string
    mediaType: string
    dataUrl: string
    size: number
  }>
}

export interface InstalledToolPluginDto {
  id: string
  manifest: {
    id: string
    guid?: string
    name: string
    version: string
    description: string
    icon?: string
    author?: string
    runtime: 'native' | 'browser'
    platforms?: Array<'desktop' | 'browser'>
    appIds?: string[]
    dependencies?: Array<{
      id: string
      guid: string
      name?: string
      version?: string
    }>
    config: Array<{
      key: string
      label: string
      type: 'string' | 'number' | 'boolean' | 'secret'
      required: boolean
      description?: string
      placeholder?: string
      defaultValue?: string | number | boolean
    }>
    tools: Array<{
      name: string
      description: string
      file?: string
      platforms?: Array<'desktop' | 'browser'>
      appIds?: string[]
      parameters: Record<string, unknown>
    }>
    skills: Array<{
      name: string
      description: string
      file?: string
      content?: string
      mode: 'on-demand' | 'always'
    }>
  }
  installDir: string
  enabled: boolean
  config: Record<string, string | number | boolean>
  installedAt: number
  updatedAt: number
}

export type PluginInstallResult =
  | { ok: true; plugin: InstalledToolPluginDto; upgraded: boolean }
  | { ok: false; error: string }

export interface PluginsBridge {
  list(): Promise<InstalledToolPluginDto[]>
  installFromPath(sourcePath: string): Promise<PluginInstallResult>
  /**
   * 从渲染进程读到的内容安装：宿主没有真实路径时的唯一通路。
   *
   * 拖入的 `File` 在 WebView 里不带路径，而原生 drop 事件又到不了 Avalonia
   * （WebView 是独立原生子窗口）。所以内容由页面读出来、宿主落成暂存目录，
   * 之后与 `installFromPath` 走同一个安装器。
   */
  installFromUpload(payload: PackageUploadPayload): Promise<PluginInstallResult>
  uninstall(pluginId: string): Promise<boolean>
  setEnabled(pluginId: string, enabled: boolean): Promise<InstalledToolPluginDto | null>
  updateConfig(
    pluginId: string,
    config: Record<string, string | number | boolean>
  ): Promise<InstalledToolPluginDto | null>
  /** 按需读取已安装插件随附的 Skill 文档（渐进式披露） */
  readSkill(pluginId: string, skillName: string): Promise<string | null>
  /** 在主进程真正执行已启用 node 插件的工具脚本 */
  invokeTool(
    pluginId: string,
    toolName: string,
    args: Record<string, unknown>,
    workspaceDir?: string
  ): Promise<PluginToolInvokeResult>
  /** 读取已启用 browser 插件包内的脚本文件，供渲染进程动态装载 */
  readScript(pluginId: string, relativePath: string): Promise<string | null>
  /**
   * 把拖入的 `File` 解析为宿主可见的真实本机路径。
   *
   * 沙箱里的 `File` 只是内容句柄，**不携带路径**。Electron 靠 `webUtils.getPathForFile`
   * 的私有扩展同步取回，WebKitGTK 没有等价物，因此契约必须是异步的：
   * 宿主在原生 drop 事件里拿到 URI 后预置一张缓存，命中时立即返回；
   * 拿不到就返回 `null`，调用方降级为「把内容写进临时目录」。
   */
  resolveLocalPath(file: File): Promise<string | null>
}
