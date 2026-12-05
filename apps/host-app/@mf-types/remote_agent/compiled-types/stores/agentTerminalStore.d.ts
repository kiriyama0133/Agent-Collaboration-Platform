import { type RunCommandResult, type RunSshResult, type ShellOutputEvent } from '@agent/platform';
export type TerminalStatus = 'running' | 'succeeded' | 'failed';
export interface TerminalSession {
    id: string;
    command: string;
    /** 模型请求的壳（`auto` 也算），实际跑的是哪个由结果回填 */
    requestedShell: string;
    shell?: string;
    degraded?: boolean;
    cwd: string;
    status: TerminalStatus;
    exitCode?: number;
    timedOut?: boolean;
    startedAt: number;
    elapsedMs?: number;
    output: string;
    /** 主进程那边已经截断过输出 */
    truncated: boolean;
    /** 面板关着的时候又来了一段输出 */
    unread: boolean;
}
/**
 * 伪终端记录。命令在主进程里跑，这里只负责收：一条命令一个会话，
 * 实时输出按 `sessionId` 归位，跑完补上退出码与耗时。
 * 面板可以随便开关——记录在 store 里，不跟着组件卸载。
 */
export declare const useAgentTerminalStore: import("pinia").StoreDefinition<"remote-agent-terminal", Pick<{
    sessions: import("vue").Ref<{
        id: string;
        command: string;
        requestedShell: string;
        shell?: string | undefined;
        degraded?: boolean | undefined;
        cwd: string;
        status: TerminalStatus;
        exitCode?: number | undefined;
        timedOut?: boolean | undefined;
        startedAt: number;
        elapsedMs?: number | undefined;
        output: string;
        truncated: boolean;
        unread: boolean;
    }[], TerminalSession[] | {
        id: string;
        command: string;
        requestedShell: string;
        shell?: string | undefined;
        degraded?: boolean | undefined;
        cwd: string;
        status: TerminalStatus;
        exitCode?: number | undefined;
        timedOut?: boolean | undefined;
        startedAt: number;
        elapsedMs?: number | undefined;
        output: string;
        truncated: boolean;
        unread: boolean;
    }[]>;
    visible: import("vue").Ref<boolean, boolean>;
    running: import("vue").ComputedRef<number>;
    hasAny: import("vue").ComputedRef<boolean>;
    begin: (input: {
        command: string;
        cwd?: string;
        shell?: string;
    }) => string;
    finish: (id: string, result: RunCommandResult | RunSshResult) => void;
    fail: (id: string, message: string) => void;
    clear: () => void;
    append: (event: ShellOutputEvent) => void;
    setVisible: (value: boolean) => void;
}, "sessions" | "visible">, Pick<{
    sessions: import("vue").Ref<{
        id: string;
        command: string;
        requestedShell: string;
        shell?: string | undefined;
        degraded?: boolean | undefined;
        cwd: string;
        status: TerminalStatus;
        exitCode?: number | undefined;
        timedOut?: boolean | undefined;
        startedAt: number;
        elapsedMs?: number | undefined;
        output: string;
        truncated: boolean;
        unread: boolean;
    }[], TerminalSession[] | {
        id: string;
        command: string;
        requestedShell: string;
        shell?: string | undefined;
        degraded?: boolean | undefined;
        cwd: string;
        status: TerminalStatus;
        exitCode?: number | undefined;
        timedOut?: boolean | undefined;
        startedAt: number;
        elapsedMs?: number | undefined;
        output: string;
        truncated: boolean;
        unread: boolean;
    }[]>;
    visible: import("vue").Ref<boolean, boolean>;
    running: import("vue").ComputedRef<number>;
    hasAny: import("vue").ComputedRef<boolean>;
    begin: (input: {
        command: string;
        cwd?: string;
        shell?: string;
    }) => string;
    finish: (id: string, result: RunCommandResult | RunSshResult) => void;
    fail: (id: string, message: string) => void;
    clear: () => void;
    append: (event: ShellOutputEvent) => void;
    setVisible: (value: boolean) => void;
}, "running" | "hasAny">, Pick<{
    sessions: import("vue").Ref<{
        id: string;
        command: string;
        requestedShell: string;
        shell?: string | undefined;
        degraded?: boolean | undefined;
        cwd: string;
        status: TerminalStatus;
        exitCode?: number | undefined;
        timedOut?: boolean | undefined;
        startedAt: number;
        elapsedMs?: number | undefined;
        output: string;
        truncated: boolean;
        unread: boolean;
    }[], TerminalSession[] | {
        id: string;
        command: string;
        requestedShell: string;
        shell?: string | undefined;
        degraded?: boolean | undefined;
        cwd: string;
        status: TerminalStatus;
        exitCode?: number | undefined;
        timedOut?: boolean | undefined;
        startedAt: number;
        elapsedMs?: number | undefined;
        output: string;
        truncated: boolean;
        unread: boolean;
    }[]>;
    visible: import("vue").Ref<boolean, boolean>;
    running: import("vue").ComputedRef<number>;
    hasAny: import("vue").ComputedRef<boolean>;
    begin: (input: {
        command: string;
        cwd?: string;
        shell?: string;
    }) => string;
    finish: (id: string, result: RunCommandResult | RunSshResult) => void;
    fail: (id: string, message: string) => void;
    clear: () => void;
    append: (event: ShellOutputEvent) => void;
    setVisible: (value: boolean) => void;
}, "begin" | "finish" | "fail" | "clear" | "append" | "setVisible">>;
