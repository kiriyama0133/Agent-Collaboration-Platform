/** 与 MafService.WebApi.Hubs.SearchProviderConfigDto 对齐，后端不回传 ApiKey */
export interface SearchProviderConfigDto {
  providerId: string
  endpoint: string
  maxResults: number
  hasApiKey: boolean
}

export interface SearchProviderConfigInput {
  providerId: string
  apiKey: string
  endpoint: string
  maxResults: number
}
