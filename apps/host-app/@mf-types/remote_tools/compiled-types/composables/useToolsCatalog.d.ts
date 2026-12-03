import { type PluginInstallResult } from '@agent/platform';
import { type McpServerRecord, type McpTransportType } from '@agent/tools';
import type { PluginManifest } from '@kiriyama-agent/tool-sdk';
export interface BuiltinPluginState {
    installed: boolean;
    enabled: boolean;
    config: Record<string, string | number | boolean>;
}
export interface BuiltinPluginEntry {
    manifest: PluginManifest;
    installed: boolean;
    enabled: boolean;
    config: Record<string, string | number | boolean>;
    /** desktop: 落地磁盘并由 SQLite 管理；web: 浏览器内置注册 */
    source: 'desktop' | 'web';
}
export interface UpsertMcpPayload {
    id?: string;
    pluginId?: string;
    name: string;
    transportType: McpTransportType;
    endpointOrCommand: string;
    configValues: Record<string, string>;
    description?: string;
}
export declare function useToolsCatalog(): {
    searchQuery: import("vue").Ref<string, string>;
    loadingPlugins: import("vue").Ref<boolean, boolean>;
    installingPlugin: import("vue").Ref<boolean, boolean>;
    installedBuiltin: import("vue").ComputedRef<BuiltinPluginEntry[]>;
    availableBuiltin: import("vue").ComputedRef<BuiltinPluginEntry[]>;
    installedMcp: import("vue").ComputedRef<{
        name: string;
        transportType: "sse" | "streamable-http" | "stdio" | "plugin";
        endpointOrCommand: string;
        configValues: Record<string, string>;
        id: string;
        enabled: boolean;
        updatedAt: number;
        pluginId?: string | undefined;
        description?: string | undefined;
    }[]>;
    availablePlugins: import("vue").ComputedRef<{
        id: string;
        displayName: string;
        description: string;
        supportedTransports: string[];
        defaultEndpoint?: string | null | undefined;
        configFields: {
            key: string;
            label: string;
            required: boolean;
            secret: boolean;
            placeholder?: string | null | undefined;
            defaultValue?: string | null | undefined;
        }[];
    }[]>;
    refreshDesktopPlugins: () => Promise<void>;
    refreshBackendPlugins: () => Promise<void>;
    installDroppedFile: (file: File) => Promise<PluginInstallResult>;
    saveBuiltinPlugin: (pluginId: string, config: Record<string, string | number | boolean>, installed?: boolean) => Promise<void>;
    toggleBuiltinPlugin: (pluginId: string) => Promise<void>;
    uninstallBuiltinPlugin: (pluginId: string) => Promise<{
        ok: true;
    } | {
        ok: false;
        error: string;
    }>;
    upsertMcpServer: (payload: UpsertMcpPayload) => {
        ok: true;
        record: McpServerRecord;
    } | {
        ok: false;
        error: string;
    };
    toggleMcpServer: (id: string) => void;
    removeMcpServer: (id: string) => boolean;
};
