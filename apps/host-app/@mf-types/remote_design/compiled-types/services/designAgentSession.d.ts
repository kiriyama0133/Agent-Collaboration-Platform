import { type ConversationDto, type ConversationMessageDto } from '@agent/api-client';
import { type AgentImage } from '@agent/tools';
export declare function describeDesignAgentError(error: unknown): string;
export interface DesignAgentHandlers {
    thoughtStart(text: string): void;
    thoughtDelta(text: string): void;
    toolStart(callId: string, name: string, args: Record<string, unknown>): void;
    toolResult(callId: string, result: string, failed: boolean, images?: AgentImage[]): void;
    delta(text: string): void;
}
export declare function designAgentIdOf(canvasId: string): string;
export declare function listDesignConversations(canvasId: string): Promise<ConversationDto[]>;
export declare function loadDesignConversationMessages(conversationId: string): Promise<ConversationMessageDto[]>;
export declare function runDesignAgentTurn(canvasId: string, canvasName: string, conversationId: string | null, prompt: string, handlers: DesignAgentHandlers, signal?: AbortSignal): Promise<string>;
