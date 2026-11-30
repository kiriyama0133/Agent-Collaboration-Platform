import type { HubConnection } from '@microsoft/signalr'
import type { SearchProviderConfigDto, SearchProviderConfigInput } from '../model/searchProvider'

/** 与 MafService.WebApi.Hubs.AiProviderHub 的方法名保持一致，模型与搜索共用 /hubs/ai */
const HubMethods = {
  getSearchConfig: 'GetSearchConfig',
  setSearchConfig: 'SetSearchConfig',
} as const

/** 读取当前生效的搜索配置（ApiKey 永远不会回传） */
export function fetchSearchProviderConfig(connection: HubConnection): Promise<SearchProviderConfigDto> {
  return connection.invoke<SearchProviderConfigDto>(HubMethods.getSearchConfig)
}

/** apiKey 留空表示沿用已保存的 Key（仅限服务商未变） */
export function configureSearchProvider(
  connection: HubConnection,
  input: SearchProviderConfigInput
): Promise<SearchProviderConfigDto> {
  return connection.invoke<SearchProviderConfigDto>(
    HubMethods.setSearchConfig,
    input.providerId,
    input.apiKey,
    input.endpoint,
    input.maxResults
  )
}
