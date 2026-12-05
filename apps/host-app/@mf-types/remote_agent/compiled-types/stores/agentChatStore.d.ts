import type { ChatAttachmentDto, ConversationDto } from '@agent/api-client';
import type { AgentFileChange, AgentImage } from '@agent/tools';
import { type AgentPrompt, type AgentTurnContext } from '../services/agentTurn';
import { type CanvasReference } from '../services/canvasMentions';
export type AgentPhase = 'thinking' | 'generating' | 'tool_running' | 'finished' | 'error';
export type AgentStepKind = 'thought' | 'tool';
export type AgentStepStatus = 'running' | 'completed' | 'failed';
export type AgentMessageStatus = 'streaming' | 'done' | 'failed';
export interface AgentStep {
    id: string;
    kind: AgentStepKind;
    status: AgentStepStatus;
    /** thought 的推理文本，tool 步骤留空 */
    content: string;
    toolName?: string;
    /** 模型给的调用 id：同轮多个工具时靠它把结果对回正确的步骤 */
    callId?: string;
    args?: unknown;
    result?: string;
    /** 写工具留下的前后快照；只给 UI 渲染 diff，不回填后端 */
    change?: AgentFileChange;
    /** 截图工具产出的图片，只给 UI 预览 */
    images?: AgentImage[];
    durationMs?: number;
}
export interface AgentMessage {
    id: string;
    role: 'user' | 'assistant';
    content: string;
    status: AgentMessageStatus;
    phase: AgentPhase;
    steps: AgentStep[];
    startedAt: number;
    durationMs?: number;
    error?: string;
    /** 用户消息里 @ 引用的文件路径，只用于回看时展示 */
    references?: string[];
    /** 用户消息引用的 OpenPencil 画布实例 */
    canvasReferences?: CanvasReference[];
    /** 用户消息带的图片。历史消息里只有元信息，dataUrl 为空 */
    attachments?: ChatAttachmentDto[];
}
export declare const useAgentChatStore: import("pinia").StoreDefinition<"remote-agent-chat", Pick<{
    messages: import("vue").Ref<{
        id: string;
        role: "user" | "assistant";
        content: string;
        status: AgentMessageStatus;
        phase: AgentPhase;
        steps: {
            id: string;
            kind: AgentStepKind;
            status: AgentStepStatus;
            content: string;
            toolName?: string
            /** 模型给的调用 id：同轮多个工具时靠它把结果对回正确的步骤 */
             | undefined;
            callId?: string | undefined;
            args?: unknown;
            result?: string
            /** 写工具留下的前后快照；只给 UI 渲染 diff，不回填后端 */
             | undefined;
            change?: {
                path: string;
                before: string;
                after: string;
            } | undefined;
            images?: {
                name: string;
                mediaType: string;
                dataUrl: string;
                size: number;
            }[] | undefined;
            durationMs?: number | undefined;
        }[];
        startedAt: number;
        durationMs?: number | undefined;
        error?: string
        /** 用户消息里 @ 引用的文件路径，只用于回看时展示 */
         | undefined;
        references?: string[]
        /** 用户消息引用的 OpenPencil 画布实例 */
         | undefined;
        canvasReferences?: {
            id: string;
            name: string;
        }[] | undefined;
        attachments?: {
            name: string;
            mediaType: string;
            dataUrl: string;
            size: number;
        }[] | undefined;
    }[], AgentMessage[] | {
        id: string;
        role: "user" | "assistant";
        content: string;
        status: AgentMessageStatus;
        phase: AgentPhase;
        steps: {
            id: string;
            kind: AgentStepKind;
            status: AgentStepStatus;
            content: string;
            toolName?: string
            /** 模型给的调用 id：同轮多个工具时靠它把结果对回正确的步骤 */
             | undefined;
            callId?: string | undefined;
            args?: unknown;
            result?: string
            /** 写工具留下的前后快照；只给 UI 渲染 diff，不回填后端 */
             | undefined;
            change?: {
                path: string;
                before: string;
                after: string;
            } | undefined;
            images?: {
                name: string;
                mediaType: string;
                dataUrl: string;
                size: number;
            }[] | undefined;
            durationMs?: number | undefined;
        }[];
        startedAt: number;
        durationMs?: number | undefined;
        error?: string
        /** 用户消息里 @ 引用的文件路径，只用于回看时展示 */
         | undefined;
        references?: string[]
        /** 用户消息引用的 OpenPencil 画布实例 */
         | undefined;
        canvasReferences?: {
            id: string;
            name: string;
        }[] | undefined;
        attachments?: {
            name: string;
            mediaType: string;
            dataUrl: string;
            size: number;
        }[] | undefined;
    }[]>;
    isRunning: import("vue").Ref<boolean, boolean>;
    conversations: import("vue").Ref<{
        id: string;
        title: string;
        isPinned: boolean;
        agentId: string;
        userId: string | null;
        tenantId: string | null;
        modelId: string;
        lastSequence: number;
        status: number;
        createdAt: string;
        updatedAt: string;
    }[], ConversationDto[] | {
        id: string;
        title: string;
        isPinned: boolean;
        agentId: string;
        userId: string | null;
        tenantId: string | null;
        modelId: string;
        lastSequence: number;
        status: number;
        createdAt: string;
        updatedAt: string;
    }[]>;
    activeId: import("vue").Ref<string | undefined, string | undefined>;
    loadingHistory: import("vue").Ref<boolean, boolean>;
    historyError: import("vue").Ref<string | undefined, string | undefined>;
    send: (prompt: AgentPrompt, context: Omit<AgentTurnContext, "prompt" | "conversationId" | "references">, onFileChange?: (change: AgentFileChange) => void, onWorkspaceChange?: () => void) => Promise<void>;
    stop: () => void;
    open: (id: string) => Promise<void>;
    restore: () => Promise<void>;
    startNew: () => void;
    reset: () => void;
    refreshConversations: () => Promise<ConversationDto[]>;
}, "messages" | "isRunning" | "conversations" | "activeId" | "loadingHistory" | "historyError">, Pick<{
    messages: import("vue").Ref<{
        id: string;
        role: "user" | "assistant";
        content: string;
        status: AgentMessageStatus;
        phase: AgentPhase;
        steps: {
            id: string;
            kind: AgentStepKind;
            status: AgentStepStatus;
            content: string;
            toolName?: string
            /** 模型给的调用 id：同轮多个工具时靠它把结果对回正确的步骤 */
             | undefined;
            callId?: string | undefined;
            args?: unknown;
            result?: string
            /** 写工具留下的前后快照；只给 UI 渲染 diff，不回填后端 */
             | undefined;
            change?: {
                path: string;
                before: string;
                after: string;
            } | undefined;
            images?: {
                name: string;
                mediaType: string;
                dataUrl: string;
                size: number;
            }[] | undefined;
            durationMs?: number | undefined;
        }[];
        startedAt: number;
        durationMs?: number | undefined;
        error?: string
        /** 用户消息里 @ 引用的文件路径，只用于回看时展示 */
         | undefined;
        references?: string[]
        /** 用户消息引用的 OpenPencil 画布实例 */
         | undefined;
        canvasReferences?: {
            id: string;
            name: string;
        }[] | undefined;
        attachments?: {
            name: string;
            mediaType: string;
            dataUrl: string;
            size: number;
        }[] | undefined;
    }[], AgentMessage[] | {
        id: string;
        role: "user" | "assistant";
        content: string;
        status: AgentMessageStatus;
        phase: AgentPhase;
        steps: {
            id: string;
            kind: AgentStepKind;
            status: AgentStepStatus;
            content: string;
            toolName?: string
            /** 模型给的调用 id：同轮多个工具时靠它把结果对回正确的步骤 */
             | undefined;
            callId?: string | undefined;
            args?: unknown;
            result?: string
            /** 写工具留下的前后快照；只给 UI 渲染 diff，不回填后端 */
             | undefined;
            change?: {
                path: string;
                before: string;
                after: string;
            } | undefined;
            images?: {
                name: string;
                mediaType: string;
                dataUrl: string;
                size: number;
            }[] | undefined;
            durationMs?: number | undefined;
        }[];
        startedAt: number;
        durationMs?: number | undefined;
        error?: string
        /** 用户消息里 @ 引用的文件路径，只用于回看时展示 */
         | undefined;
        references?: string[]
        /** 用户消息引用的 OpenPencil 画布实例 */
         | undefined;
        canvasReferences?: {
            id: string;
            name: string;
        }[] | undefined;
        attachments?: {
            name: string;
            mediaType: string;
            dataUrl: string;
            size: number;
        }[] | undefined;
    }[]>;
    isRunning: import("vue").Ref<boolean, boolean>;
    conversations: import("vue").Ref<{
        id: string;
        title: string;
        isPinned: boolean;
        agentId: string;
        userId: string | null;
        tenantId: string | null;
        modelId: string;
        lastSequence: number;
        status: number;
        createdAt: string;
        updatedAt: string;
    }[], ConversationDto[] | {
        id: string;
        title: string;
        isPinned: boolean;
        agentId: string;
        userId: string | null;
        tenantId: string | null;
        modelId: string;
        lastSequence: number;
        status: number;
        createdAt: string;
        updatedAt: string;
    }[]>;
    activeId: import("vue").Ref<string | undefined, string | undefined>;
    loadingHistory: import("vue").Ref<boolean, boolean>;
    historyError: import("vue").Ref<string | undefined, string | undefined>;
    send: (prompt: AgentPrompt, context: Omit<AgentTurnContext, "prompt" | "conversationId" | "references">, onFileChange?: (change: AgentFileChange) => void, onWorkspaceChange?: () => void) => Promise<void>;
    stop: () => void;
    open: (id: string) => Promise<void>;
    restore: () => Promise<void>;
    startNew: () => void;
    reset: () => void;
    refreshConversations: () => Promise<ConversationDto[]>;
}, never>, Pick<{
    messages: import("vue").Ref<{
        id: string;
        role: "user" | "assistant";
        content: string;
        status: AgentMessageStatus;
        phase: AgentPhase;
        steps: {
            id: string;
            kind: AgentStepKind;
            status: AgentStepStatus;
            content: string;
            toolName?: string
            /** 模型给的调用 id：同轮多个工具时靠它把结果对回正确的步骤 */
             | undefined;
            callId?: string | undefined;
            args?: unknown;
            result?: string
            /** 写工具留下的前后快照；只给 UI 渲染 diff，不回填后端 */
             | undefined;
            change?: {
                path: string;
                before: string;
                after: string;
            } | undefined;
            images?: {
                name: string;
                mediaType: string;
                dataUrl: string;
                size: number;
            }[] | undefined;
            durationMs?: number | undefined;
        }[];
        startedAt: number;
        durationMs?: number | undefined;
        error?: string
        /** 用户消息里 @ 引用的文件路径，只用于回看时展示 */
         | undefined;
        references?: string[]
        /** 用户消息引用的 OpenPencil 画布实例 */
         | undefined;
        canvasReferences?: {
            id: string;
            name: string;
        }[] | undefined;
        attachments?: {
            name: string;
            mediaType: string;
            dataUrl: string;
            size: number;
        }[] | undefined;
    }[], AgentMessage[] | {
        id: string;
        role: "user" | "assistant";
        content: string;
        status: AgentMessageStatus;
        phase: AgentPhase;
        steps: {
            id: string;
            kind: AgentStepKind;
            status: AgentStepStatus;
            content: string;
            toolName?: string
            /** 模型给的调用 id：同轮多个工具时靠它把结果对回正确的步骤 */
             | undefined;
            callId?: string | undefined;
            args?: unknown;
            result?: string
            /** 写工具留下的前后快照；只给 UI 渲染 diff，不回填后端 */
             | undefined;
            change?: {
                path: string;
                before: string;
                after: string;
            } | undefined;
            images?: {
                name: string;
                mediaType: string;
                dataUrl: string;
                size: number;
            }[] | undefined;
            durationMs?: number | undefined;
        }[];
        startedAt: number;
        durationMs?: number | undefined;
        error?: string
        /** 用户消息里 @ 引用的文件路径，只用于回看时展示 */
         | undefined;
        references?: string[]
        /** 用户消息引用的 OpenPencil 画布实例 */
         | undefined;
        canvasReferences?: {
            id: string;
            name: string;
        }[] | undefined;
        attachments?: {
            name: string;
            mediaType: string;
            dataUrl: string;
            size: number;
        }[] | undefined;
    }[]>;
    isRunning: import("vue").Ref<boolean, boolean>;
    conversations: import("vue").Ref<{
        id: string;
        title: string;
        isPinned: boolean;
        agentId: string;
        userId: string | null;
        tenantId: string | null;
        modelId: string;
        lastSequence: number;
        status: number;
        createdAt: string;
        updatedAt: string;
    }[], ConversationDto[] | {
        id: string;
        title: string;
        isPinned: boolean;
        agentId: string;
        userId: string | null;
        tenantId: string | null;
        modelId: string;
        lastSequence: number;
        status: number;
        createdAt: string;
        updatedAt: string;
    }[]>;
    activeId: import("vue").Ref<string | undefined, string | undefined>;
    loadingHistory: import("vue").Ref<boolean, boolean>;
    historyError: import("vue").Ref<string | undefined, string | undefined>;
    send: (prompt: AgentPrompt, context: Omit<AgentTurnContext, "prompt" | "conversationId" | "references">, onFileChange?: (change: AgentFileChange) => void, onWorkspaceChange?: () => void) => Promise<void>;
    stop: () => void;
    open: (id: string) => Promise<void>;
    restore: () => Promise<void>;
    startNew: () => void;
    reset: () => void;
    refreshConversations: () => Promise<ConversationDto[]>;
}, "open" | "stop" | "reset" | "send" | "restore" | "startNew" | "refreshConversations">>;
