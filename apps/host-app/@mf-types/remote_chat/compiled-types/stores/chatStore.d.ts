export type ChatMessageStatus = 'pending' | 'streaming' | 'done';
export interface ChatMessage {
    id: string;
    role: 'user' | 'assistant';
    content: string;
    status: ChatMessageStatus;
}
export interface ConversationSummary {
    id: string;
    title: string;
    lastSequence: number;
    updatedAt: string;
}
export declare const useChatStore: import("pinia").StoreDefinition<"remote-chat-internal", Pick<{
    messages: import("vue").Ref<{
        id: string;
        role: "user" | "assistant";
        content: string;
        status: ChatMessageStatus;
    }[], ChatMessage[] | {
        id: string;
        role: "user" | "assistant";
        content: string;
        status: ChatMessageStatus;
    }[]>;
    isSending: import("vue").Ref<boolean, boolean>;
    conversations: import("vue").Ref<{
        id: string;
        title: string;
        lastSequence: number;
        updatedAt: string;
    }[], ConversationSummary[] | {
        id: string;
        title: string;
        lastSequence: number;
        updatedAt: string;
    }[]>;
    activeConversationId: import("vue").Ref<string | null, string | null>;
    activeConversation: import("vue").ComputedRef<{
        id: string;
        title: string;
        lastSequence: number;
        updatedAt: string;
    } | null>;
    selectConversation: (conversationId: string | null) => void;
    setConversations: (list: ConversationSummary[]) => void;
    upsertConversation: (conversation: ConversationSummary) => void;
    removeConversation: (conversationId: string) => void;
    setMessages: (list: ChatMessage[]) => void;
    appendUserMessage: (content: string) => string;
    beginAssistantMessage: () => string;
    appendAssistantDelta: (messageId: string, delta: string) => void;
    endAssistantMessage: (messageId: string) => void;
    removeMessage: (messageId: string) => void;
}, "messages" | "isSending" | "conversations" | "activeConversationId">, Pick<{
    messages: import("vue").Ref<{
        id: string;
        role: "user" | "assistant";
        content: string;
        status: ChatMessageStatus;
    }[], ChatMessage[] | {
        id: string;
        role: "user" | "assistant";
        content: string;
        status: ChatMessageStatus;
    }[]>;
    isSending: import("vue").Ref<boolean, boolean>;
    conversations: import("vue").Ref<{
        id: string;
        title: string;
        lastSequence: number;
        updatedAt: string;
    }[], ConversationSummary[] | {
        id: string;
        title: string;
        lastSequence: number;
        updatedAt: string;
    }[]>;
    activeConversationId: import("vue").Ref<string | null, string | null>;
    activeConversation: import("vue").ComputedRef<{
        id: string;
        title: string;
        lastSequence: number;
        updatedAt: string;
    } | null>;
    selectConversation: (conversationId: string | null) => void;
    setConversations: (list: ConversationSummary[]) => void;
    upsertConversation: (conversation: ConversationSummary) => void;
    removeConversation: (conversationId: string) => void;
    setMessages: (list: ChatMessage[]) => void;
    appendUserMessage: (content: string) => string;
    beginAssistantMessage: () => string;
    appendAssistantDelta: (messageId: string, delta: string) => void;
    endAssistantMessage: (messageId: string) => void;
    removeMessage: (messageId: string) => void;
}, "activeConversation">, Pick<{
    messages: import("vue").Ref<{
        id: string;
        role: "user" | "assistant";
        content: string;
        status: ChatMessageStatus;
    }[], ChatMessage[] | {
        id: string;
        role: "user" | "assistant";
        content: string;
        status: ChatMessageStatus;
    }[]>;
    isSending: import("vue").Ref<boolean, boolean>;
    conversations: import("vue").Ref<{
        id: string;
        title: string;
        lastSequence: number;
        updatedAt: string;
    }[], ConversationSummary[] | {
        id: string;
        title: string;
        lastSequence: number;
        updatedAt: string;
    }[]>;
    activeConversationId: import("vue").Ref<string | null, string | null>;
    activeConversation: import("vue").ComputedRef<{
        id: string;
        title: string;
        lastSequence: number;
        updatedAt: string;
    } | null>;
    selectConversation: (conversationId: string | null) => void;
    setConversations: (list: ConversationSummary[]) => void;
    upsertConversation: (conversation: ConversationSummary) => void;
    removeConversation: (conversationId: string) => void;
    setMessages: (list: ChatMessage[]) => void;
    appendUserMessage: (content: string) => string;
    beginAssistantMessage: () => string;
    appendAssistantDelta: (messageId: string, delta: string) => void;
    endAssistantMessage: (messageId: string) => void;
    removeMessage: (messageId: string) => void;
}, "selectConversation" | "setConversations" | "upsertConversation" | "removeConversation" | "setMessages" | "appendUserMessage" | "beginAssistantMessage" | "appendAssistantDelta" | "endAssistantMessage" | "removeMessage">>;
