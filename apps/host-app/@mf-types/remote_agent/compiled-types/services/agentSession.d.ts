import { type ConversationDto, type ConversationMessageDto, type HubConnection } from '@agent/api-client';
import { type AgentTool } from '@agent/fs/tools';
export declare function connect(): Promise<HubConnection>;
export declare function getTool(name: string): AgentTool | undefined;
/**
 * 项目是会话的归属（后端 AgentId）：换项目等于换一份会话列表，
 * 当前会话必须一起丢掉，否则新项目的消息会写进上一个项目的会话。
 */
export declare function setProject(id: string | undefined): void;
export declare function getConversationId(): string | undefined;
export declare function listConversations(): Promise<ConversationDto[]>;
/** 打开历史会话：先取消息再切 id，拉取失败时仍停在原来那条上 */
export declare function openConversation(id: string): Promise<ConversationMessageDto[]>;
/** 会话按需创建：第一次发消息才建，避免打开面板就多出一条空会话 */
export declare function ensureConversation(prompt: string): Promise<string>;
export declare function resetConversation(): void;
