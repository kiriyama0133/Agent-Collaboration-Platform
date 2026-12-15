/**
 * 输入框草稿：按会话存，切走再切回来还在。
 * 读失败返回空串、写失败静默——草稿是锦上添花，不能因为库不可用把发送拦下来。
 */
export declare function loadDraft(conversationId: string): Promise<string>;
export declare function saveDraft(conversationId: string, content: string): Promise<void>;
