/** 与 MafService.WebApi.Hubs.AiProviderHub 的契约对齐，后端不回传 ApiKey */
export interface AiProviderConfigDto {
  endpoint: string
  modelId: string
  agentName: string
  configuredAtUtc: string
}

export interface AiProviderConfigInput {
  endpoint: string
  apiKey: string
  modelId: string
  timeoutSeconds?: number
}
