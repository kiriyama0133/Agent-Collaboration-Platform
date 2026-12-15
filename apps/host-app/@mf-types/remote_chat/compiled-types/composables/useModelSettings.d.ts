import { type MafAiConfigDto } from '@kiriyama-agent/remote-sdk';
import { type ModelProviderId } from '../constants/modelProviders';
export declare function useModelSettings(): {
    providerId: import("vue").Ref<ModelProviderId, ModelProviderId>;
    provider: import("vue").ComputedRef<import("../constants/modelProviders").ModelProvider>;
    endpoint: import("vue").Ref<string, string>;
    modelId: import("vue").Ref<string, string>;
    apiKey: import("vue").Ref<string, string>;
    loading: import("vue").Ref<boolean, boolean>;
    saving: import("vue").Ref<boolean, boolean>;
    canApply: import("vue").ComputedRef<boolean>;
    current: import("vue").Ref<{
        endpoint: string;
        modelId: string;
        hasApiKey: boolean;
    } | null, MafAiConfigDto | {
        endpoint: string;
        modelId: string;
        hasApiKey: boolean;
    } | null>;
    load: () => Promise<void>;
    selectProvider: (id: ModelProviderId) => void;
    apply: () => Promise<void>;
    disconnect: () => undefined;
};
