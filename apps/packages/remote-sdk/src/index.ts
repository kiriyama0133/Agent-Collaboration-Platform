export {
  generatePluginGuid,
  type PluginSlotContextMap,
  type PluginSlotName,
  type PluginUiMountProps,
  type SlotContextOf,
} from '@kiriyama-agent/plugin-tool'

export {
  createUnavailableMafBridge,
  DEFAULT_AGENT_ID,
  isMafError,
  MafError,
  unwrapMaf,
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
  type MafBridge,
  type MafChatStreamHandle,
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
  type MafToolDeclaration,
} from '@agent/platform'

// --- Contracts ---
export {
  REMOTE_HOST_CONTEXT_KEY,
  type RemoteDockWidget,
  type RemoteNavBadge,
  type RemoteNavBadgeDescriptor,
  type RemoteNavBadgeTone,
  type RemoteNavigationPayload,
  type RemoteNavMetaPatch,
  type RemotePickPathOptions,
  type RemoteSettingsSection,
  type RemoteToastAction,
  type RemoteToastOptions,
  type ShellSlotName,
} from './contracts/host'

export type { RemoteTaskReporterOptions } from './contracts/taskActivity'

export {
  defineRemoteApp,
  dockRegionSchema,
  dockVisibilityScopeSchema,
  generateRemoteAppGuid,
  HOST_API_VERSION,
  isHostApiCompatible,
  parseRemoteAppManifest,
  remoteAppDockWidgetManifestSchema,
  remoteAppExposesSchema,
  remoteAppManifestSchema,
  remoteAppNativeModuleSchema,
  remoteAppNavLabelSchema,
  remoteAppNavSchema,
  remoteAppNavSectionSchema,
  remoteAppPermissionSchema,
  remoteAppSettingsTabSchema,
  resolveRemoteNavLabel,
  type DefineRemoteAppInput,
  type DockRegion,
  type DockVisibilityScope,
  type RemoteAppDockWidgetManifest,
  type RemoteAppExposes,
  type RemoteAppManifest,
  type RemoteAppNativeModule,
  type RemoteAppNav,
  type RemoteAppNavLabel,
  type RemoteAppNavSection,
  type RemoteAppPermission,
  type RemoteAppSettingsTab,
} from './contracts/manifest'

// --- Interfaces ---
export type {
  RemoteHostContext,
  RemoteIpcBridge,
  RemoteLifecycleHooks,
} from './interfaces/host'
export type { MafClient } from './interfaces/maf'
export type { StoreProxyExecutors, StoreProxyRunResult } from './interfaces/store'
export type { RemoteTaskReporter } from './interfaces/taskActivity'

// --- Capabilities ---
export {
  CAPABILITY_REGISTRY_KEY,
  HOST_APPS_CAPABILITY_ID,
  disposeRemoteCapabilities,
  getRemoteCapability,
  onCapabilitiesChange,
  registerRemoteCapability,
  useCapability,
  useHostApps,
  type CapabilityEntry,
  type CapabilityRegistry,
  type HostAppInfo,
  type HostAppsCapability,
  type HostToastOptions,
} from './capabilities/registry'

// --- Implementations ---
export { createMafClient } from './maf/client'
export {
  createStoreProxy,
  migrateAppStore,
  StoreAccessError,
  useAppStore,
} from './store/sqlite'
export {
  defineRemoteStore,
  disposeRemoteStores,
  FONT_SIZE_PX,
  globalStore,
  pinia,
  remoteStorageKey,
  remoteStoreId,
  useSharedState,
  type FontSize,
  type GlobalStoreInstance,
  type GlobalUserProfile,
  type LocaleCode,
  type ThemeMode,
  type UserStatus,
} from './state/shared'
export {
  createStandaloneHostContext,
  provideRemoteHost,
  useRemoteHost,
  useRequiredRemoteHost,
} from './host/context'
export { createRemoteTaskReporter } from './host/taskActivity'
