import { type Ref } from 'vue';
/**
 * 把输入框和会话绑定：切到哪个会话就装哪个会话的草稿，边打边存。
 * 这是微应用自己的 SQLite 用法示例——schema 在 `db/schema.ts`，宿主只执行 SQL。
 */
export declare function useDraftPersistence(inputPrompt: Ref<string>): void;
