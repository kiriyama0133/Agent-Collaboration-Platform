/**
 * 动态微应用清单、安装状态与 OTA 注册表数据契约（纯模型，无桥接接口）。
 */

export type RemoteAppPlatformTag = 'desktop' | 'browser'

export type RemoteAppPermissionTag =
  | 'native:invoke'
  | 'plugin:invoke'
  | 'storage:private'
  | 'dialog:open'
  | 'clipboard'
  | 'shell:open-external'

export interface RemoteAppNativeModuleDto {
  /** 微应用包内 C# Node-API 模块相对路径，如 `native/Maf.Chat.dll` */
  entry: string
}

export interface RemoteAppManifestDto {
  id: string
  federationName: string
  guid: string
  name: string
  version: string
  description: string
  author?: string
  hostApiVersion: string
  platforms: RemoteAppPlatformTag[]
  nav: {
    label: string | Record<string, string>
    labelKey?: string
    icon?: string
    section: 'primary' | 'bottom'
    order: number
  }
  settingsTab?: {
    id?: string
    label: string | Record<string, string>
    icon?: string
    order: number
  }
  dockWidgets?: Array<{
    id: string
    region: 'top-left' | 'top-center' | 'top-right' | 'bottom-left' | 'bottom-right'
    scope: 'global' | 'active-app'
    order: number
    expose: string
  }>
  exposes: {
    app: string
    sidebar?: string
    navActions?: string
    settings?: string
  }
  entry: string
  nativeModule?: RemoteAppNativeModuleDto
  readme?: string
  dependencies: Array<{
    id: string
    guid: string
    name?: string
    version?: string
  }>
  permissions: RemoteAppPermissionTag[]
  sha256?: string
}

export interface InstalledRemoteAppDto {
  id: string
  federationName: string
  guid: string
  activeVersion: string
  previousVersion: string | null
  installRoot: string
  entryPath: string
  manifest: RemoteAppManifestDto
  enabled: boolean
  installedAt: number
  updatedAt: number
}

export type RemoteAppInstallResult =
  | { ok: true; app: InstalledRemoteAppDto }
  | { ok: false; error: string }

export interface RemoteAppRegistryItemDto {
  id: string
  guid?: string
  name: string
  version: string
  description?: string
  downloadUrl: string
  sha256?: string
  hostApiVersion?: string
  platforms?: RemoteAppPlatformTag[]
}
