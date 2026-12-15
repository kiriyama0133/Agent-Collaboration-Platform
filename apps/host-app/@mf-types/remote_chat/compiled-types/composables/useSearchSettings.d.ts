import { type MafSearchConfigDto } from '@kiriyama-agent/remote-sdk';
import { type SearchProviderId } from '../constants/searchProviders';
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
    } | null, MafSearchConfigDto | {
        providerId: string;
        endpoint: string;
        maxResults: number;
        hasApiKey: boolean;
    } | null>;
    keepsStoredKey: import("vue").ComputedRef<boolean>;
    load: () => Promise<void>;
    selectProvider: (id: SearchProviderId) => void;
    apply: () => Promise<void>;
    disconnect: () => undefined;
};
