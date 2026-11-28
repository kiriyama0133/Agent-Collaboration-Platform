import type { HubConnection } from '@microsoft/signalr'
import { apiConfig } from '../../config'
import { buildHubConnection } from '../../signalr/hub'
import type { AiProviderConfigDto, AiProviderConfigInput } from '../model/aiProvider'

/** 与 MafService.WebApi.Hubs.AiProviderHub 的方法名保持一致 */
const HubMethods = {
  getProviderConfig: 'GetProviderConfig',
  setProviderConfig: 'SetProviderConfig',
} as const

export function createSettingsConnection(): HubConnection {
  return buildHubConnection(`${apiConfig.baseUrl}${apiConfig.aiHubPath}`)
}

/** 读取当前生效的模型配置（ApiKey 永远不会回传） */
export function fetchAiProviderConfig(connection: HubConnection): Promise<AiProviderConfigDto> {
  return connection.invoke<AiProviderConfigDto>(HubMethods.getProviderConfig)
}

/** 热更新 OpenAI 兼容客户端，立即对后续对话生效 */
export function configureAiProvider(
  connection: HubConnection,
  input: AiProviderConfigInput
): Promise<AiProviderConfigDto> {
  return connection.invoke<AiProviderConfigDto>(
    HubMethods.setProviderConfig,
    input.endpoint,
    input.apiKey,
    input.modelId,
    input.timeoutSeconds ?? null
  )
}
