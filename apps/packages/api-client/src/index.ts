export { apiConfig, getApiBaseUrl, resolveUrl, setApiBaseUrl } from './config'
export { parseServerError, type ServerErrorDescription } from './errors'
export { ApiError, request, type RequestOptions } from './http/client'
export {
  buildHubConnection,
  startHubConnection,
  HubConnectionTimeoutError,
  HUB_CONNECT_TIMEOUT_MS,
} from './signalr/hub'
export {
  createConversationConnection,
  fetchConversations,
  fetchMessages,
  createConversation,
  renameConversation,
  setConversationPinned,
  deleteConversation,
  onConversationsChanged,
  streamChat,
  registerClientTools,
  submitToolResult,
  fetchMcpPlugins,
  DEFAULT_AGENT_ID,
  type ClientToolDeclarationDto,
  type FetchConversationsOptions,
  type McpPluginConfigFieldDto,
  type McpPluginDescriptorDto,
  type McpServerConfigWireDto,
} from './chat/api/conversations'
export type { ChatAttachmentDto } from './chat/model/attachment'
export type { ConversationDto, ConversationMessageDto } from './chat/model/conversation'
export type {
  ChatStreamEvent,
  ChatStreamEventName,
  ChatTraceStepDto,
  ChatUsage,
} from './chat/model/chatStreamEvent'
export { createSettingsConnection, fetchAiProviderConfig, configureAiProvider } from './settings/api/aiProviders'
export type { AiProviderConfigDto, AiProviderConfigInput } from './settings/model/aiProvider'
export { fetchSearchProviderConfig, configureSearchProvider } from './settings/api/searchProviders'
export type { SearchProviderConfigDto, SearchProviderConfigInput } from './settings/model/searchProvider'
export type { HubConnection } from '@microsoft/signalr'
