export declare const openPencilBuiltinPlugin: import("@kiriyama-agent/tool-sdk").DefinedToolPlugin<Record<string, unknown>>;
/**
 * 将 OpenPencil 5 个核心工具注册到全局联邦单例 toolRegistry：
 * 不仅 Design 页面内置 AI 对话可用，切到 Agent 工作区时也能直接调用画布工具。
 */
export declare function ensureOpenPencilToolsRegistered(): void;
