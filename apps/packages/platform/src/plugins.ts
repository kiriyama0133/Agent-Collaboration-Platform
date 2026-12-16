/**
 * 桌面端自有工具插件桥接契约（存储在主进程 SQLite `tool_plugins` 表，文件落在 userData/plugins/<id>）。
 */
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
    runtime: 'node' | 'browser'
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
    uiExtensions?: Array<{
      id: string
      slot: string
      file?: string
      platforms?: Array<'desktop' | 'browser'>
      appIds?: string[]
      order?: number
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
  uninstall(pluginId: string): Promise<boolean>
  setEnabled(pluginId: string, enabled: boolean): Promise<InstalledToolPluginDto | null>
  updateConfig(
    pluginId: string,
    config: Record<string, string | number | boolean>
  ): Promise<InstalledToolPluginDto | null>
  /** 按需读取已安装插件随附的 Skill 文档（渐进式披露） */
  readSkill(pluginId: string, skillName: string): Promise<string | null>
  /** 仅在宿主认领桥中提供；全局 agentBridge.plugins 不暴露此执行入口 */
  invokeTool?(
    pluginId: string,
    toolName: string,
    args: Record<string, unknown>,
    workspaceDir?: string
  ): Promise<PluginToolInvokeResult>
  /** 读取已启用 browser 插件包内的脚本文件，供渲染进程动态装载 */
  readScript(pluginId: string, relativePath: string): Promise<string | null>
  /** 通过 Electron webUtils.getPathForFile 获取拖拽文件的真实本机路径 */
  getPathForFile(file: File): string
}
