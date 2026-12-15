declare function create(): import("drizzle-orm/sqlite-proxy").SqliteRemoteDatabase<import("@kiriyama-agent/remote-sdk").StoreProxyRunResult, import("drizzle-orm").EmptyRelations>;
export type ChatDatabase = ReturnType<typeof create>;
/** 微应用在 setup 里调一次；失败不缓存，下次调用还能重试 */
export declare function openChatDatabase(): Promise<ChatDatabase>;
export {};
