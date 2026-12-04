import { type ChatMessage } from '../stores/chatStore';
/**
 * 聊天会话 Composable
 * 全局状态（登录用户、主题、语言）来自 `@agent/app-state` 单例；
 * 会话与消息属于本应用内部状态，走 `useChatStore()`。
 */
export declare function useChatSession(): {
    inputPrompt: import("vue").Ref<string, string>;
    currentUser: import("vue").ComputedRef<{
        userId: string;
        username: string;
        email: string;
        tenantId: string;
        companyName: string;
        status: import("@agent/app-state").UserStatus;
        avatarUrl?: string | undefined;
    } | null>;
    currentTheme: import("vue").ComputedRef<import("@agent/app-state").ThemeMode>;
    currentLocale: import("vue").ComputedRef<import("@agent/locales").SupportedLocale>;
    openConversation: (conversationId: string) => Promise<void>;
    createConversation: (clearHistory?: boolean) => Promise<string | null>;
    renameConversation: (conversationId: string, title: string) => Promise<void>;
    setPinned: (conversationId: string, pinned: boolean) => Promise<void>;
    deleteConversation: (conversationId: string) => Promise<void>;
    sendMessage: () => Promise<void>;
    stopStreaming: () => void;
    messages: import("vue").Ref<{
        id: string;
        role: "user" | "assistant";
        content: string;
        status: import("../stores/chatStore").ChatMessageStatus;
        phase: import("../stores/chatStore").AgentPhase;
        steps: {
            id: string;
            kind: import("../stores/chatStore").AgentStepKind;
            status: import("../stores/chatStore").AgentStepStatus;
            content: string;
            toolName?: string | undefined;
            toolCallId?: string | undefined;
            args?: unknown;
            result?: string | undefined;
            durationMs?: number | undefined;
        }[];
        startedAt: number;
        durationMs?: number | undefined;
        usage?: {
            inputTokens: number;
            outputTokens: number;
            cachedInputTokens: number;
            reasoningTokens: number;
        } | undefined;
        context?: {
            estimatedInputTokens: number;
            budgetTokens: number;
            droppedMessages: number;
        } | undefined;
        error?: string | undefined;
    }[], ChatMessage[] | {
        id: string;
        role: "user" | "assistant";
        content: string;
        status: import("../stores/chatStore").ChatMessageStatus;
        phase: import("../stores/chatStore").AgentPhase;
        steps: {
            id: string;
            kind: import("../stores/chatStore").AgentStepKind;
            status: import("../stores/chatStore").AgentStepStatus;
            content: string;
            toolName?: string | undefined;
            toolCallId?: string | undefined;
            args?: unknown;
            result?: string | undefined;
            durationMs?: number | undefined;
        }[];
        startedAt: number;
        durationMs?: number | undefined;
        usage?: {
            inputTokens: number;
            outputTokens: number;
            cachedInputTokens: number;
            reasoningTokens: number;
        } | undefined;
        context?: {
            estimatedInputTokens: number;
            budgetTokens: number;
            droppedMessages: number;
        } | undefined;
        error?: string | undefined;
    }[]>;
    isSending: import("vue").Ref<boolean, boolean>;
    isLoadingMessages: import("vue").Ref<boolean, boolean>;
    conversations: import("vue").Ref<{
        id: string;
        title: string;
        isPinned: boolean;
        lastSequence: number;
        updatedAt: string;
    }[], import("../stores/chatStore").ConversationSummary[] | {
        id: string;
        title: string;
        isPinned: boolean;
        lastSequence: number;
        updatedAt: string;
    }[]>;
    activeConversationId: import("vue").Ref<string | null, string | null>;
    activeConversation: import("vue").ComputedRef<{
        id: string;
        title: string;
        isPinned: boolean;
        lastSequence: number;
        updatedAt: string;
    } | null>;
};
