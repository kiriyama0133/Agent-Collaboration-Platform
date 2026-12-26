import type {
  InstalledToolPluginDto,
  PluginInstallResult,
  PluginToolInvokeResult,
} from '../contracts/plugins'

export interface PluginsBridge {
  list(): Promise<InstalledToolPluginDto[]>
  installFromPath(sourcePath: string): Promise<PluginInstallResult>
  uninstall(pluginId: string): Promise<boolean>
  setEnabled(pluginId: string, enabled: boolean): Promise<InstalledToolPluginDto | null>
  updateConfig(
    pluginId: string,
    config: Record<string, string | number | boolean>
  ): Promise<InstalledToolPluginDto | null>
  readSkill(pluginId: string, skillName: string): Promise<string | null>
  invokeTool?(
    pluginId: string,
    toolName: string,
    args: Record<string, unknown>,
    workspaceDir?: string
  ): Promise<PluginToolInvokeResult>
  readScript(pluginId: string, relativePath: string): Promise<string | null>
  getPathForFile(file: File): string
}
