/**
 * 运行平台判定。整个前端只允许这里有「我跑在 web 还是桌面」这个知识，
 * 业务代码读的是能力（capabilities），不是平台名。
 */

import type { PluginToolInvokeResult } from './plugins'
import type { RemoteAppsPrivateBridge } from './remoteApps'
import type { BoundStoreTransport } from './store'

export {
  clampShellLimits,
  DEFAULT_SHELL_LIMITS,
  SHELL_LIMITS_BOUNDS,
  type ShellLimits,
} from './shell'
export {
  AGENT_LIMITS_BOUNDS,
  clampAgentLimits,
  clampAppSettings,
  clampChatLimits,
  clampProviderConfig,
  clampServerConfig,
  DEFAULT_AGENT_LIMITS,
  DEFAULT_APP_SETTINGS,
  DEFAULT_CHAT_LIMITS,
  DEFAULT_PROVIDER_CONFIG,
  DEFAULT_SERVER_CONFIG,
  mergeAppSettings,
  SETTINGS_GROUPS,
  type AgentLimits,
  type AppSettings,
  type ChatLimits,
  type ProviderConfig,
  type ServerConfig,
  type SettingsBridge,
  type SettingsGroup,
} from './settings'
export {
  AGENT_MODULE_ID,
  CHAT_MODULE_ID,
  createMafBridge,
  createUnavailableMafBridge,
  DEFAULT_AGENT_ID,
  DESIGN_MODULE_ID,
  isMafError,
  MAF_MODULE_ID,
  MafError,
  NATIVE_CHANNELS,
  unwrapMaf,
  type NativeInvoke,
  type ChatAttachmentDto,
  type ChatStreamEvent,
  type ChatStreamEventName,
  type ChatTraceStepDto,
  type ChatUsage,
  type ConversationDto,
  type ConversationMessageDto,
  type MafAiConfigDto,
  type MafAiConfigInput,
  type MafAgentMode,
  type MafBridge,
  type MafChatStreamHandle,
  type MafConversationListOptions,
  type MafErrorDto,
  type MafMcpServerDto,
  type MafMcpServerInput,
  type MafMcpStatus,
  type MafMcpTransport,
  type MafPlanDecisionDto,
  type MafPlanDecisionInput,
  type MafPlanOptionDto,
  type MafPlanProposalDto,
  type MafPlanStepDto,
  type MafResult,
  type MafRuntimeSnapshot,
  type MafSearchConfigDto,
  type MafSearchConfigInput,
  type MafStartChatRequest,
  type MafToolDeclaration,
} from './maf'
export type {
  InstalledToolPluginDto,
  PluginInstallResult,
  PluginToolInvokeResult,
  PluginsBridge,
} from './plugins'
export type {
  InstalledRemoteAppDto,
  RemoteAppInstallResult,
  RemoteAppManifestDto,
  RemoteAppNativeModuleDto,
  RemoteAppPermissionTag,
  RemoteAppPlatformTag,
  RemoteAppRegistryItemDto,
  RemoteAppsBridge,
  RemoteAppsPrivateBridge,
} from './remoteApps'
export type {
  DesignCanvasManifest,
  DesignCanvasMetaRecord,
  DesignStorageBridge,
} from './design'
export type {
  RunCommandRequest,
  RunCommandResult,
  RunSshRequest,
  RunSshResult,
  ShellFailure,
  ShellFailureCode,
  ShellKind,
  ShellOutputEvent,
  ShellRequest,
  ShellResult,
  ShellSelection,
  ShellTransport,
} from './shell'
export {
  createBoundStoreBridge,
  createUnavailableStoreBridge,
  STORE_APP_ID_PATTERN,
  STORE_CHANNELS,
  type BoundStoreTransport,
  type StoreBridge,
  type StoreMethod,
  type StoreQueryData,
  type StoreQueryRequest,
  type StoreResult,
  type StoreRowMode,
} from './store'

/** 桌面端 preload 注入的公共非跨应用桥 */
export const DESKTOP_BRIDGE_KEY = 'agentBridge'

/** 仅允许宿主启动期一次性认领的特权桥入口名（认领后即失效，微应用无法二次获取） */
export const HOST_CLAIM_BRIDGE_KEY = '__claimHostBridge'

export interface HostPrivilegedBridge {
  invokeNative(appId: string, method: string, payloadJson: string): Promise<string>
  store: BoundStoreTransport
  invokePluginTool(
    pluginId: string,
    toolName: string,
    args: Record<string, unknown>,
    workspaceDir?: string
  ): Promise<PluginToolInvokeResult>
  remoteAppPrivate: RemoteAppsPrivateBridge
}

let claimedHostBridge: HostPrivilegedBridge | null | undefined

/** 宿主应用在同步启动期调用一次，收走跨应用特权通道并保存在宿主模块闭包内 */
export function claimHostBridge(): HostPrivilegedBridge | null {
  if (claimedHostBridge !== undefined) return claimedHostBridge
  if (typeof window === 'undefined') {
    claimedHostBridge = null
    return null
  }

  const claim = (window as unknown as Record<string, unknown>)[HOST_CLAIM_BRIDGE_KEY]
  if (typeof claim !== 'function') {
    claimedHostBridge = null
    return null
  }

  claimedHostBridge = (claim as () => HostPrivilegedBridge)()
  return claimedHostBridge
}

export type RuntimeKind = 'web' | 'desktop'

/** 只区分标题栏布局会不一样的三种；其他平台按 linux 处理 */
export type DesktopPlatform = 'darwin' | 'win32' | 'linux'

/**
 * 无边框窗口的自绘标题栏需要的最小能力集。定义在这里而不是 fs 包：
 * 标题栏（design-system）和桥接层（fs/bridge）都要用它，平台能力是共同的下游。
 */
export interface DesktopWindowControls {
  platform: DesktopPlatform
  minimize(): void
  toggleMaximize(): void
  close(): void
  getState(): Promise<{ maximized: boolean }>
  /** 返回取消订阅函数 */
  onStateChange(listener: (state: { maximized: boolean }) => void): () => void
}

/** 工作区导出：web 只能打压缩包下载；desktop 的文件本来就在磁盘上，没有"导出"这个动作 */
export type WorkspaceExportMode = 'archive' | 'native'

export interface RuntimeCapabilities {
  storage: 'opfs' | 'native'
  workspaceExport: WorkspaceExportMode
  /** 手动重扫文件树：桌面端目录由磁盘持有、工具落盘会自己刷新，不需要这个按钮 */
  workspaceRefresh: boolean
  /** 本机命令执行。没有它就没有 run_command / run_ssh，也没有终端面板 */
  shell: boolean
}

export interface RuntimeInfo {
  kind: RuntimeKind
  capabilities: RuntimeCapabilities
}

const WEB: RuntimeInfo = {
  kind: 'web',
  capabilities: { storage: 'opfs', workspaceExport: 'archive', workspaceRefresh: true, shell: false },
}

/**
 * 桌面端的项目是用户自己选的真实目录：文件不用打包带走，目录也不用手动重扫。
 * 这两件事都是能力差异，不是"猜一下这是不是浏览器"。
 */
function desktopInfo(): RuntimeInfo {
  const bridge = (window as { agentBridge?: { shell?: unknown } }).agentBridge

  return {
    kind: 'desktop',
    capabilities: {
      storage: 'native',
      workspaceExport: 'native',
      workspaceRefresh: false,
      // 只有桥真的暴露了执行通道才算有这个能力：面板与工具声明都挂在这一个判据上
      shell: typeof bridge?.shell === 'function',
    },
  }
}

let cached: RuntimeInfo | undefined

/**
 * 只看 preload 有没有注入 `window.agentBridge`，不看 UA：
 * Electron 的 UA 里也带 Chrome，靠它猜必然误判；
 * 而「有没有桥」本身就已经决定了 FS 后端，判定依据只能有一个。
 */
export function detectRuntime(): RuntimeInfo {
  cached ??= hasDesktopBridge() ? desktopInfo() : WEB
  return cached
}

export function hasDesktopBridge(): boolean {
  return typeof window !== 'undefined' && DESKTOP_BRIDGE_KEY in window
}
