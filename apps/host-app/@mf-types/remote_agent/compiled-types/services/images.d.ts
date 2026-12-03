import type { ChatAttachmentDto } from '@agent/api-client';
/** 单条消息最多几张图。后端按同样数字校验，超了整条请求会被拒 */
export declare const MAX_ATTACHMENTS = 4;
/**
 * 把粘贴/拖入的图片文件变成可以随消息发送的附件。
 * 重新编码而不是直接读原文件：截图 PNG 常常 2~4 MB，压成 JPEG 后通常只剩十分之一。
 */
export declare function fileToAttachment(file: File): Promise<ChatAttachmentDto>;
/** base64 每 4 个字符对应 3 字节，够用且不用把整串解回 Uint8Array */
export declare function base64Bytes(dataUrl: string): number;
/** 文件名用的时间戳：20261203-181500 */
export declare function timestampSlug(): string;
