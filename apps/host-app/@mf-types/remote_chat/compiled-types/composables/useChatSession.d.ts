/**
 * 聊天会话 Composable
 * 全局状态（登录用户、主题、语言）直接读取宿主暴露的 `host_app/globalStore` 单例；
 * 会话与消息属于本应用内部状态，走 `useChatStore()`。
 */
export declare function useChatSession(): {
    messages: {
        id: string;
        role: "user" | "assistant";
        content: string;
        status: import("../stores/chatStore").ChatMessageStatus;
    }[];
    isSending: import("vue").ComputedRef<boolean>;
    conversations: {
        id: string;
        title: string;
        lastSequence: number;
        updatedAt: string;
    }[];
    activeConversationId: import("vue").ComputedRef<string | null>;
    activeConversation: import("vue").ComputedRef<{
        id: string;
        title: string;
        lastSequence: number;
        updatedAt: string;
    } | null>;
    inputPrompt: import("vue").Ref<string, string>;
    currentUser: import("vue").ComputedRef<import("host_app/globalStore").GlobalUserProfile | null>;
    currentTheme: import("vue").ComputedRef<import("host_app/globalStore").ThemeMode>;
    currentLocale: import("vue").ComputedRef<import("host_app/globalStore").LocaleCode>;
    openConversation: (conversationId: string) => Promise<void>;
    createConversation: (clearHistory?: boolean) => Promise<string | null>;
    deleteConversation: (conversationId: string) => Promise<void>;
    sendMessage: () => Promise<void>;
};
