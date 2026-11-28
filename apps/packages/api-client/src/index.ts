export { apiConfig, resolveUrl } from './config'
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
  deleteConversation,
  onConversationsChanged,
  streamChat,
} from './chat/api/conversations'
export type { ConversationDto, ConversationMessageDto } from './chat/model/conversation'
export { createSettingsConnection, fetchAiProviderConfig, configureAiProvider } from './settings/api/aiProviders'
export type { AiProviderConfigDto, AiProviderConfigInput } from './settings/model/aiProvider'
export type { HubConnection } from '@microsoft/signalr'
