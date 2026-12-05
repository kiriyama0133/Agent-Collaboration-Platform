import { type AiProviderConfigDto } from '@agent/api-client';
import { type ModelProviderId } from '../constants/modelProviders';
/**
 * 模型配置走 /hubs/ai：打开设置面板时建连并读当前配置，关闭时断开。
 *
 * ApiKey 后端只在内存里留着，重启就没了；本机把它存在 sqlite 里（桌面端），
 * 打开这个面板时先补推一次，用户不用每次启动都重新粘一遍。
 */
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
        agentName: string;
        configuredAtUtc: string;
    } | null, AiProviderConfigDto | {
        endpoint: string;
        modelId: string;
        agentName: string;
        configuredAtUtc: string;
    } | null>;
    load: () => Promise<void>;
    selectProvider: (id: ModelProviderId) => void;
    apply: () => Promise<void>;
    disconnect: () => void;
};
