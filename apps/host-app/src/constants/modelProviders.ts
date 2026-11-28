export type ModelProviderId =
  | 'openai'
  | 'anthropic'
  | 'google'
  | 'deepseek'
  | 'kimi'
  | 'qwen'
  | 'mistral'
  | 'meta'
  | 'xai'
  | 'groq'
  | 'ollama'
  | 'custom'

export interface ModelProvider {
  id: ModelProviderId
  /** 品牌名不需要翻译，只有 custom 用 i18n 文案 */
  name: string
  /** Lobe Icons 的图标名；带 -color 的是彩色版，其余为 currentColor 单色 */
  icon?: string
  mono?: boolean
  endpoint: string
  modelId: string
}

const LOBE_ICON_BASE = 'https://unpkg.com/@lobehub/icons-static-svg@1.106.0/icons'

export function lobeIconUrl(icon: string): string {
  return `${LOBE_ICON_BASE}/${icon}.svg`
}

/** 所有服务商都走 OpenAI 兼容协议，endpoint / modelId 只是推荐值，可随时改 */
export const MODEL_PROVIDERS: readonly ModelProvider[] = [
  { id: 'openai', name: 'OpenAI', icon: 'openai', mono: true, endpoint: 'https://api.openai.com/v1', modelId: 'gpt-4o-mini' },
  { id: 'anthropic', name: 'Anthropic', icon: 'anthropic', mono: true, endpoint: 'https://api.anthropic.com/v1', modelId: 'claude-sonnet-4-5' },
  { id: 'google', name: 'Google Gemini', icon: 'google-color', endpoint: 'https://generativelanguage.googleapis.com/v1beta/openai', modelId: 'gemini-2.5-flash' },
  { id: 'deepseek', name: 'DeepSeek', icon: 'deepseek-color', endpoint: 'https://api.deepseek.com/v1', modelId: 'deepseek-chat' },
  { id: 'kimi', name: 'Kimi', icon: 'kimi-color', endpoint: 'https://api.moonshot.cn/v1', modelId: 'kimi-latest' },
  { id: 'qwen', name: 'Qwen', icon: 'qwen-color', endpoint: 'https://dashscope.aliyuncs.com/compatible-mode/v1', modelId: 'qwen-plus' },
  { id: 'mistral', name: 'Mistral', icon: 'mistral-color', endpoint: 'https://api.mistral.ai/v1', modelId: 'mistral-large-latest' },
  { id: 'meta', name: 'Meta Llama', icon: 'meta-color', endpoint: '', modelId: 'llama-3.3-70b-versatile' },
  { id: 'xai', name: 'xAI', icon: 'xai', mono: true, endpoint: 'https://api.x.ai/v1', modelId: 'grok-4' },
  { id: 'groq', name: 'Groq', icon: 'groq', mono: true, endpoint: 'https://api.groq.com/openai/v1', modelId: 'llama-3.3-70b-versatile' },
  { id: 'ollama', name: 'Ollama', icon: 'ollama', mono: true, endpoint: 'http://localhost:11434/v1', modelId: 'llama3.2' },
  { id: 'custom', name: '', endpoint: '', modelId: '' },
]

/** Meta 没有官方托管端点，需要用户填写自建或第三方网关 */
export const PROVIDERS_REQUIRING_ENDPOINT = new Set<ModelProviderId>(['meta', 'custom'])

export function findProvider(id: ModelProviderId): ModelProvider {
  return MODEL_PROVIDERS.find((provider) => provider.id === id) ?? MODEL_PROVIDERS[0]
}
