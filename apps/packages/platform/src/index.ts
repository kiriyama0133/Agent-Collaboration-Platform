/**
 * `@agent/platform` 统一对外入口：
 * - `contracts/*`：纯数据模型、DTO、错误信封与边界常量
 * - `interfaces/*`：跨进程端口与桥接接口
 * - `maf/*` / `store/*` / `runtime/*`：传输适配器、运行环境判定与宿主特权桥认领
 */

// --- Contracts ---
export {
  clampShellLimits,
  DEFAULT_SHELL_LIMITS,
  SHELL_LIMITS_BOUNDS,
  type RunCommandRequest,
  type RunCommandResult,
  type RunSshRequest,
  type RunSshResult,
  type ShellFailure,
  type ShellFailureCode,
  type ShellKind,
  type ShellLimits,
  type ShellOutputEvent,
  type ShellRequest,
  type ShellResult,
  type ShellSelection,
} from './contracts/shell'

export {
  clampAppSettings,
  DEFAULT_APP_SETTINGS,
  mergeAppSettings,
  SETTINGS_GROUPS,
  type AppSettings,
  type AppSettingsPatch,
  type SettingsGroup,
} from './contracts/settings'

export {
  DEFAULT_AGENT_ID,
  NATIVE_CHANNELS,
  type ChatAttachmentDto,
  type ChatStreamEvent,
  type ChatStreamEventName,
  type ChatTraceStepDto,
  type ChatUsage,
  type ConversationDto,
  type ConversationMessageDto,
  type CoreChatStreamEventName,
  type MafAiConfigDto,
  type MafAiConfigInput,
  type MafChatStreamHandle,
  type MafContextOptionsDto,
  type MafConversationListOptions,
  type MafErrorDto,
  type MafMcpServerDto,
  type MafMcpServerInput,
  type MafMcpStatus,
  type MafMcpTransport,
  type MafResult,
  type MafRuntimeSnapshot,
  type MafSearchConfigDto,
  type MafSearchConfigInput,
  type MafStartChatRequest,
  type MafSummaryAiConfigDto,
  type MafToolDeclaration,
} from './contracts/maf'

export type {
  InstalledToolPluginDto,
  PluginInstallResult,
  PluginToolInvokeResult,
} from './contracts/plugins'

export type {
  InstalledRemoteAppDto,
  RemoteAppInstallResult,
  RemoteAppManifestDto,
  RemoteAppNativeModuleDto,
  RemoteAppPermissionTag,
  RemoteAppPlatformTag,
  RemoteAppRegistryItemDto,
} from './contracts/remoteApps'

export {
  STORE_APP_ID_PATTERN,
  STORE_CHANNELS,
  type StoreMethod,
  type StoreQueryData,
  type StoreQueryRequest,
  type StoreResult,
  type StoreRowMode,
} from './contracts/store'

export {
  DESKTOP_BRIDGE_KEY,
  HOST_CLAIM_BRIDGE_KEY,
  type DesktopPlatform,
  type RuntimeCapabilities,
  type RuntimeInfo,
  type RuntimeKind,
  type WorkspaceExportMode,
} from './contracts/runtime'

// --- Interfaces ---
export type { MafBridge, NativeInvoke } from './interfaces/maf'
export type { PluginsBridge } from './interfaces/plugins'
export type { RemoteAppsBridge, RemoteAppsPrivateBridge } from './interfaces/remoteApps'
export type { ShellTransport } from './interfaces/shell'
export type { SettingsBridge } from './interfaces/settings'
export type { BoundStoreTransport, StoreBridge } from './interfaces/store'
export type { DesktopWindowControls, HostPrivilegedBridge } from './interfaces/host'

// --- Implementations ---
export { createMafBridge, createUnavailableMafBridge } from './maf/bridge'
export { isMafError, MafError, unwrapMaf } from './maf/result'
export { createBoundStoreBridge, createUnavailableStoreBridge } from './store/bridge'
export { detectRuntime, hasDesktopBridge } from './runtime/detect'
export { claimHostBridge } from './runtime/hostBridge'
