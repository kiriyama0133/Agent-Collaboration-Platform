/** 服务端错误码与传输层网络异常 → 用户友好的本地化文案 */
export declare function describeServerError(error: unknown): string | undefined;
export declare function notifyError(title: string, error?: unknown): void;
