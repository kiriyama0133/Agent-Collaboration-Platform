export declare const openPencilReadPlugin: import("@kiriyama-agent/tool-sdk").DefinedToolPlugin<Record<string, unknown>>;
export declare const openPencilWritePlugin: import("@kiriyama-agent/tool-sdk").DefinedToolPlugin<Record<string, unknown>>;
/**
 * 严格按读写职责拆分微前端工具边界（platforms / appIds 由 SDK 插件契约单一声明）：
 * - `openpencil-read`（7 个只读交付工具）：desktop + browser，分流到 `remote-design` 与 `remote-agent`；
 * - `openpencil-write`（11 个画布编辑工具）：desktop + browser，仅分流到 `remote-design`。
 */
export declare function ensureOpenPencilToolsRegistered(): void;
