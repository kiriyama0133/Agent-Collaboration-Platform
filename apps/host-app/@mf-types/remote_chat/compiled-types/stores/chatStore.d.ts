import type { ChatStreamEvent, ChatTraceStepDto } from '@agent/api-client';
export type ChatMessageStatus = 'pending' | 'streaming' | 'done' | 'failed';
/** Agent 生命周期，驱动 trace 组件的状态图标与文案 */
export type AgentPhase = 'thinking' | 'generating' | 'tool_running' | 'finished' | 'error';
export type AgentStepKind = 'thought' | 'tool';
export type AgentStepStatus = 'running' | 'completed' | 'failed';
export interface AgentStep {
    id: string;
    kind: AgentStepKind;
    status: AgentStepStatus;
    /** thought 的推理文本，tool 步骤留空 */
    content: string;
    toolName?: string;
    toolCallId?: string;
    args?: unknown;
    result?: string;
    durationMs?: number;
}
export interface ChatMessage {
    id: string;
    role: 'user' | 'assistant';
    content: string;
    status: ChatMessageStatus;
    phase: AgentPhase;
    steps: AgentStep[];
    startedAt: number;
    durationMs?: number;
    /** 仅 failed 时有值：可直接展示的友好错误说明 */
    error?: string;
}
export interface ConversationSummary {
    id: string;
    title: string;
    lastSequence: number;
    updatedAt: string;
}
/** 历史消息里的 trace 是完成态，直接映射成步骤，不走状态机 */
export declare function toAgentSteps(steps?: ChatTraceStepDto[] | null): AgentStep[];
export declare const useChatStore: import("pinia").StoreDefinition<"remote-chat-internal", Pick<{
    messages: import("vue").Ref<{
        id: string;
        role: "user" | "assistant";
        content: string;
        status: ChatMessageStatus;
        phase: AgentPhase;
        steps: {
            id: string;
            kind: AgentStepKind;
            status: AgentStepStatus;
            content: string;
            toolName?: string | undefined;
            toolCallId?: string | undefined;
            args?: unknown;
            result?: string | undefined;
            durationMs?: number | undefined;
        }[];
        startedAt: number;
        durationMs?: number
        /** 仅 failed 时有值：可直接展示的友好错误说明 */
         | undefined;
        error?: string | undefined;
    }[], ChatMessage[] | {
        id: string;
        role: "user" | "assistant";
        content: string;
        status: ChatMessageStatus;
        phase: AgentPhase;
        steps: {
            id: string;
            kind: AgentStepKind;
            status: AgentStepStatus;
            content: string;
            toolName?: string | undefined;
            toolCallId?: string | undefined;
            args?: unknown;
            result?: string | undefined;
            durationMs?: number | undefined;
        }[];
        startedAt: number;
        durationMs?: number
        /** 仅 failed 时有值：可直接展示的友好错误说明 */
         | undefined;
        error?: string | undefined;
    }[]>;
    isSending: import("vue").Ref<boolean, boolean>;
    isLoadingMessages: import("vue").Ref<boolean, boolean>;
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
    applyChatEvent: (messageId: string, event: ChatStreamEvent) => void;
    endAssistantMessage: (messageId: string) => void;
    failAssistantMessage: (messageId: string, error: string) => void;
    removeMessage: (messageId: string) => void;
}, "messages" | "isSending" | "isLoadingMessages" | "conversations" | "activeConversationId">, Pick<{
    messages: import("vue").Ref<{
        id: string;
        role: "user" | "assistant";
        content: string;
        status: ChatMessageStatus;
        phase: AgentPhase;
        steps: {
            id: string;
            kind: AgentStepKind;
            status: AgentStepStatus;
            content: string;
            toolName?: string | undefined;
            toolCallId?: string | undefined;
            args?: unknown;
            result?: string | undefined;
            durationMs?: number | undefined;
        }[];
        startedAt: number;
        durationMs?: number
        /** 仅 failed 时有值：可直接展示的友好错误说明 */
         | undefined;
        error?: string | undefined;
    }[], ChatMessage[] | {
        id: string;
        role: "user" | "assistant";
        content: string;
        status: ChatMessageStatus;
        phase: AgentPhase;
        steps: {
            id: string;
            kind: AgentStepKind;
            status: AgentStepStatus;
            content: string;
            toolName?: string | undefined;
            toolCallId?: string | undefined;
            args?: unknown;
            result?: string | undefined;
            durationMs?: number | undefined;
        }[];
        startedAt: number;
        durationMs?: number
        /** 仅 failed 时有值：可直接展示的友好错误说明 */
         | undefined;
        error?: string | undefined;
    }[]>;
    isSending: import("vue").Ref<boolean, boolean>;
    isLoadingMessages: import("vue").Ref<boolean, boolean>;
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
    applyChatEvent: (messageId: string, event: ChatStreamEvent) => void;
    endAssistantMessage: (messageId: string) => void;
    failAssistantMessage: (messageId: string, error: string) => void;
    removeMessage: (messageId: string) => void;
}, "activeConversation">, Pick<{
    messages: import("vue").Ref<{
        id: string;
        role: "user" | "assistant";
        content: string;
        status: ChatMessageStatus;
        phase: AgentPhase;
        steps: {
            id: string;
            kind: AgentStepKind;
            status: AgentStepStatus;
            content: string;
            toolName?: string | undefined;
            toolCallId?: string | undefined;
            args?: unknown;
            result?: string | undefined;
            durationMs?: number | undefined;
        }[];
        startedAt: number;
        durationMs?: number
        /** 仅 failed 时有值：可直接展示的友好错误说明 */
         | undefined;
        error?: string | undefined;
    }[], ChatMessage[] | {
        id: string;
        role: "user" | "assistant";
        content: string;
        status: ChatMessageStatus;
        phase: AgentPhase;
        steps: {
            id: string;
            kind: AgentStepKind;
            status: AgentStepStatus;
            content: string;
            toolName?: string | undefined;
            toolCallId?: string | undefined;
            args?: unknown;
            result?: string | undefined;
            durationMs?: number | undefined;
        }[];
        startedAt: number;
        durationMs?: number
        /** 仅 failed 时有值：可直接展示的友好错误说明 */
         | undefined;
        error?: string | undefined;
    }[]>;
    isSending: import("vue").Ref<boolean, boolean>;
    isLoadingMessages: import("vue").Ref<boolean, boolean>;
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
    applyChatEvent: (messageId: string, event: ChatStreamEvent) => void;
    endAssistantMessage: (messageId: string) => void;
    failAssistantMessage: (messageId: string, error: string) => void;
    removeMessage: (messageId: string) => void;
}, "selectConversation" | "setConversations" | "upsertConversation" | "removeConversation" | "setMessages" | "appendUserMessage" | "beginAssistantMessage" | "applyChatEvent" | "endAssistantMessage" | "failAssistantMessage" | "removeMessage">>;
