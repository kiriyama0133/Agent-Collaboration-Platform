/**
 * 工具插件数据模型与安装结果契约（纯模型，无桥接接口）。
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
