export type SearchProviderId = 'deepseek' | 'bocha'

export interface SearchProvider {
  id: SearchProviderId
  /** 品牌名不需要翻译 */
  name: string
  /** Lobe Icons 的图标名 */
  icon: string
  /** 默认接口地址，可改（走代理或自建网关时用） */
  endpoint: string
  /** 申请 Key 的控制台，设置页给一个直达链接 */
  consoleUrl: string
}

export const SEARCH_PROVIDERS: readonly SearchProvider[] = [
  {
    id: 'deepseek',
    name: 'DeepSeek',
    icon: 'deepseek-color',
    endpoint: 'https://api.deepseek.com/v1',
    consoleUrl: 'https://platform.deepseek.com/api_keys',
  },
  {
    id: 'bocha',
    name: '博查 Bocha',
    icon: 'bocha-color',
    endpoint: 'https://api.bochaai.com/v1',
    consoleUrl: 'https://open.bochaai.com',
  },
]

export function findSearchProvider(id: string): SearchProvider {
  return SEARCH_PROVIDERS.find((provider) => provider.id === id) ?? SEARCH_PROVIDERS[0]
}
