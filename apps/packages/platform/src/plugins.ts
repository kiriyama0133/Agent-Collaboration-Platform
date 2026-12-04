/**
 * 桌面端自有工具插件桥接契约（存储在主进程 SQLite `tool_plugins` 表，文件落在 userData/plugins/<id>）。
 */
export interface InstalledToolPluginDto {
  id: string
  manifest: {
    id: string
    name: string
    version: string
    description: string
    icon?: string
    author?: string
    runtime: 'node' | 'browser'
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
  uninstall(pluginId: string): Promise<boolean>
  setEnabled(pluginId: string, enabled: boolean): Promise<InstalledToolPluginDto | null>
  updateConfig(
    pluginId: string,
    config: Record<string, string | number | boolean>
  ): Promise<InstalledToolPluginDto | null>
  /** 按需读取已安装插件随附的 Skill 文档（渐进式披露） */
  readSkill(pluginId: string, skillName: string): Promise<string | null>
  /** 通过 Electron webUtils.getPathForFile 获取拖拽文件的真实本机路径 */
  getPathForFile(file: File): string
}
