/**
 * 桌面端动态微应用管理与 OTA 空中更新桥接契约
 * （文件落在 `<userData>/apps/<id>/<version>/`，状态由 SQLite `remote_apps` 表管理，
 * 由 `web-server.ts` Overlay 静态路由按 `/remotes/<id>/*` 同源提供）。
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
  /** 当前可通过同源静态服务访问的 remoteEntry URL 相对路径（如 `/remotes/remote-sample/remoteEntry.js`） */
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

export interface RemoteAppsBridge {
  list(): Promise<InstalledRemoteAppDto[]>
  installFromPath(sourcePath: string): Promise<RemoteAppInstallResult>
  installFromUrl(downloadUrl: string, expectedSha256?: string): Promise<RemoteAppInstallResult>
  rollback(appId: string): Promise<RemoteAppInstallResult>
  setEnabled(appId: string, enabled: boolean): Promise<InstalledRemoteAppDto | null>
  uninstall(appId: string): Promise<boolean>
  readReadme(appId: string): Promise<string | null>
  checkUpdates(registryUrl: string): Promise<RemoteAppRegistryItemDto[]>
  /** 获取 Electron 拖入 File 对象的本地磁盘路径 */
  getPathForFile(file: File): string
}

/** 仅允许宿主启动时一次性认领的微应用私有能力（防止微应用跨 appId 冒用） */
export interface RemoteAppsPrivateBridge {
  readPrivateFile(appId: string, relativePath: string): Promise<string | null>
  writePrivateFile(appId: string, relativePath: string, content: string): Promise<void>
  pickPath(
    appId: string,
    options?: { kind?: 'file' | 'directory'; title?: string; filters?: Array<{ name: string; extensions: string[] }> }
  ): Promise<string | null>
  openExternal(appId: string, url: string): Promise<void>
}
