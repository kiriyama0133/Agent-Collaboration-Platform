import { type ChatAttachmentDto } from '@agent/api-client';
import { type AgentFileChange, type AgentImage } from '@agent/tools';
import type { CanvasReference } from './canvasMentions';
export interface AgentTurnContext {
    /** 会话由 store 先建好：新建和恢复走同一条流，这里不再自己决定写进哪条 */
    conversationId: string;
    prompt: string;
    /** @ 引用到的文件路径。只给路径不给内容：模型自己用工具读，免得一次提问塞进整份工作区 */
    references?: string[];
    /** 引用的 OpenPencil 画布实例，供开发 Agent 读取结构或导出 SVG/PNG */
    canvasReferences?: CanvasReference[];
    /** 随这条提问一起发的图片（粘贴 / 截图） */
    attachments?: ChatAttachmentDto[];
    filePath?: string;
    fileName?: string;
}
export interface AgentTurnHandlers {
    thoughtStart(text: string): void;
    thoughtDelta(text: string): void;
    toolStart(callId: string, name: string, args: Record<string, unknown>): void;
    toolResult(callId: string, result: string, failed: boolean, change?: AgentFileChange, images?: AgentImage[]): void;
    delta(text: string): void;
    /** 工具改了文件后立刻回调：编辑器要马上反映，不能等下一条消息 */
    fileChanged(change: AgentFileChange): void;
}
/**
 * 一轮 agent 对话：把提示词送进 SignalR 流，遇到 tool_call 就在本端执行再回填。
 * 工具实现在浏览器里（OPFS），后端全程不碰文件——它只知道名字和 Schema。
 */
export declare function streamAgentTurn(context: AgentTurnContext, handlers: AgentTurnHandlers, signal?: AbortSignal): Promise<void>;
/** 一轮要发出去的东西：正文 + @ 引用的文件 + 引用的画布 + 图片。输入框和 store 都只认这个形状 */
export interface AgentPrompt {
    text: string;
    references: string[];
    canvasReferences?: CanvasReference[];
    attachments: ChatAttachmentDto[];
}
