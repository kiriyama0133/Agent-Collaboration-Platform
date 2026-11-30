/** 服务端错误码 → 本地化文案；未收录的码回落到服务端给的兜底文案 */
export declare function describeServerError(error: unknown): string | undefined;
export declare function notifyError(title: string, error?: unknown): void;
