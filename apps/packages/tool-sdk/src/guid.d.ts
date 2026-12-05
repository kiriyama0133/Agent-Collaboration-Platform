/**
 * 纯 JS RFC 4122 UUIDv5 生成器（零平台依赖，Browser 与 Node 结果完全一致）。
 *
 * 用于为插件生成确定性 GUID：
 * - 同一 `id@version` 每次打包生成相同 GUID，保证下游插件 `dependencies[].guid` 引用可复现；
 * - 不同 `id` 或不同 `version` 必然产生不同 GUID，防止插件引用错误或版本错配。
 */
/**
 * 基于插件 `id` 与 `version` 生成确定性 RFC 4122 UUIDv5。
 */
export declare function generatePluginGuid(id: string, version: string): string;
