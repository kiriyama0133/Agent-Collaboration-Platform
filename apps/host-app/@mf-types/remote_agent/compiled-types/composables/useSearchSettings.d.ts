import { type SearchProviderConfigDto } from '@agent/api-client';
import { type SearchProviderId } from '../constants/searchProviders';
/**
 * 搜索配置与模型配置共用 /hubs/ai，各自建连、各自断开。
 * ApiKey 只停留在内存：读回来的是 hasApiKey 布尔值，留空提交表示沿用旧值。
 */
export declare function useSearchSettings(): {
    providerId: import("vue").Ref<SearchProviderId, SearchProviderId>;
    provider: import("vue").ComputedRef<import("../constants/searchProviders").SearchProvider>;
    endpoint: import("vue").Ref<string, string>;
    maxResults: import("vue").Ref<number, number>;
    apiKey: import("vue").Ref<string, string>;
    loading: import("vue").Ref<boolean, boolean>;
    saving: import("vue").Ref<boolean, boolean>;
    canApply: import("vue").ComputedRef<boolean>;
    current: import("vue").Ref<{
        providerId: string;
        endpoint: string;
        maxResults: number;
        hasApiKey: boolean;
    } | null, SearchProviderConfigDto | {
        providerId: string;
        endpoint: string;
        maxResults: number;
        hasApiKey: boolean;
    } | null>;
    keepsStoredKey: import("vue").ComputedRef<boolean>;
    load: () => Promise<void>;
    selectProvider: (id: SearchProviderId) => void;
    apply: () => Promise<void>;
    disconnect: () => void;
};
