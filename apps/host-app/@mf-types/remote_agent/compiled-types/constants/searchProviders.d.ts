export type SearchProviderId = 'deepseek' | 'bocha';
export interface SearchProvider {
    id: SearchProviderId;
    /** 品牌名不需要翻译 */
    name: string;
    /** Lobe Icons 的图标名 */
    icon: string;
    /** 默认接口地址，可改（走代理或自建网关时用） */
    endpoint: string;
    /** 申请 Key 的控制台，设置页给一个直达链接 */
    consoleUrl: string;
}
export declare const SEARCH_PROVIDERS: readonly SearchProvider[];
export declare function findSearchProvider(id: string): SearchProvider;
