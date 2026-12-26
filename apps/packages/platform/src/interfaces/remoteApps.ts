import type {
  InstalledRemoteAppDto,
  RemoteAppInstallResult,
  RemoteAppRegistryItemDto,
} from '../contracts/remoteApps'

export interface RemoteAppsBridge {
  list(): Promise<InstalledRemoteAppDto[]>
  installFromPath(sourcePath: string): Promise<RemoteAppInstallResult>
  installFromUrl(downloadUrl: string, expectedSha256?: string): Promise<RemoteAppInstallResult>
  rollback(appId: string): Promise<RemoteAppInstallResult>
  setEnabled(appId: string, enabled: boolean): Promise<InstalledRemoteAppDto | null>
  uninstall(appId: string): Promise<boolean>
  readReadme(appId: string): Promise<string | null>
  checkUpdates(registryUrl: string): Promise<RemoteAppRegistryItemDto[]>
  getPathForFile(file: File): string
}

/** 仅允许宿主启动时一次性认领的微应用私有能力（防止微应用跨 appId 冒用） */
export interface RemoteAppsPrivateBridge {
  readPrivateFile(appId: string, relativePath: string): Promise<string | null>
  writePrivateFile(appId: string, relativePath: string, content: string): Promise<void>
  pickPath(
    appId: string,
    options?: {
      kind?: 'file' | 'directory'
      title?: string
      filters?: Array<{ name: string; extensions: string[] }>
    }
  ): Promise<string | null>
  openExternal(appId: string, url: string): Promise<void>
}
