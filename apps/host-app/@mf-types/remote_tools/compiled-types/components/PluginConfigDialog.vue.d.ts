import type { McpPluginDescriptorDto } from '@agent/api-client';
import type { McpServerRecord } from '@agent/tools';
import type { BuiltinPluginEntry, UpsertMcpPayload } from '../composables/useToolsCatalog';
type __VLS_Props = {
    open: boolean;
    mode: 'builtin' | 'mcp';
    builtinPlugin?: BuiltinPluginEntry;
    mcpPlugin?: McpPluginDescriptorDto;
    editingMcp?: McpServerRecord;
};
declare const _default: import("vue").DefineComponent<__VLS_Props, {}, {}, {}, {}, import("vue").ComponentOptionsMixin, import("vue").ComponentOptionsMixin, {
    "update:open": (value: boolean) => any;
    saveBuiltin: (pluginId: string, config: Record<string, string | number | boolean>) => any;
    saveMcp: (payload: UpsertMcpPayload) => any;
}, string, import("vue").PublicProps, Readonly<__VLS_Props> & Readonly<{
    "onUpdate:open"?: ((value: boolean) => any) | undefined;
    onSaveBuiltin?: ((pluginId: string, config: Record<string, string | number | boolean>) => any) | undefined;
    onSaveMcp?: ((payload: UpsertMcpPayload) => any) | undefined;
}>, {}, {}, {}, {}, string, import("vue").ComponentProvideOptions, false, {}, any>;
export default _default;
