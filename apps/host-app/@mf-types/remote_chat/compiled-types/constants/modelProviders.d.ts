export type ModelProviderId = 'openai' | 'anthropic' | 'google' | 'deepseek' | 'kimi' | 'qwen' | 'mistral' | 'meta' | 'xai' | 'groq' | 'ollama' | 'custom';
export interface ModelProvider {
    id: ModelProviderId;
    /** 品牌名不需要翻译，只有 custom 用 i18n 文案 */
    name: string;
    /** Lobe Icons 的图标名 */
    icon?: string;
    mono?: boolean;
    endpoint: string;
    modelId: string;
}
/** 所有服务商都走 OpenAI 兼容协议，endpoint / modelId 只是推荐值，可随时改 */
export declare const MODEL_PROVIDERS: readonly ModelProvider[];
/** Meta 没有官方托管端点，需要用户填写自建或第三方网关 */
export declare const PROVIDERS_REQUIRING_ENDPOINT: Set<ModelProviderId>;
export declare function findProvider(id: ModelProviderId): ModelProvider;
