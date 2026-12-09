/**
 * 桌面端动态微应用管理与 OTA 空中更新桥接契约
 * （文件落在 `<userData>/apps/<id>/<version>/`，状态由 SQLite `remote_apps` 表管理，
 * 由 `web-server.ts` Overlay 静态路由按 `/remotes/<id>/*` 同源提供）。
 */

import type { PackageUploadPayload } from './packageDrop'

export type RemoteAppPlatformTag = 'desktop' | 'browser'

export type RemoteAppPermissionTag =
  | 'plugin:invoke'
  | 'storage:private'
  | 'dialog:open'
  | 'clipboard'
  | 'shell:open-external'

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
  /** 同 `PluginsBridge.installFromUpload`：页面读内容、宿主落盘后再走安装器 */
  installFromUpload(payload: PackageUploadPayload): Promise<RemoteAppInstallResult>
  installFromUrl(downloadUrl: string, expectedSha256?: string): Promise<RemoteAppInstallResult>
  rollback(appId: string): Promise<RemoteAppInstallResult>
  setEnabled(appId: string, enabled: boolean): Promise<InstalledRemoteAppDto | null>
  uninstall(appId: string): Promise<boolean>
  readReadme(appId: string): Promise<string | null>
  checkUpdates(registryUrl: string): Promise<RemoteAppRegistryItemDto[]>
  /** 受控私有沙箱存储（需 manifest.permissions 包含 'storage:private'） */
  readPrivateFile(appId: string, relativePath: string): Promise<string | null>
  writePrivateFile(appId: string, relativePath: string, content: string): Promise<void>
  /** 受控原生文件/目录选择（需 'dialog:open'） */
  pickPath(
    appId: string,
    options?: { kind?: 'file' | 'directory'; title?: string; filters?: Array<{ name: string; extensions: string[] }> }
  ): Promise<string | null>
  /** 受控外链打开（需 'shell:open-external'） */
  openExternal(appId: string, url: string): Promise<void>
  /** 把拖入的 `File` 解析为真实本机路径；宿主拿不到路径时返回 null */
  resolveLocalPath(file: File): Promise<string | null>
}
