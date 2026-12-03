import type { RunCommandResult, RunSshResult, ShellLimits, ShellTransport } from '@agent/platform';
import type { AgentTool } from '@agent/fs/tools';
/** 命令能在项目里留下任意文件，UI 收到它的结果要整棵树重读 */
export declare const COMMAND_TOOL_NAME = "run_command";
/**
 * 终端记录口。工具只管"跑了什么、结果如何"，怎么显示是 store 的事：
 * 记录下来的东西要能经受面板开关、组件卸载，所以不放在调用链上。
 */
export interface TerminalRecorder {
    begin(input: {
        command: string;
        cwd?: string;
        shell?: string;
    }): string;
    finish(id: string, result: RunCommandResult | RunSshResult): void;
    fail(id: string, message: string): void;
}
/**
 * 命令类工具是纯伪工具：声明上报给后端进 prompt，执行留在本机主进程。
 * web 端拿不到 `shell` 通道，这些工具就根本不会出现——模型看不见不存在的能力。
 *
 * 超时边界来自设置面板，所以要进声明文案：模型按 60 秒规划、实际被 30 秒砍掉，
 * 它没有任何线索能想明白为什么。
 */
export declare function createShellTools(shell: ShellTransport, projectId: () => string | undefined, limits: ShellLimits, terminal?: TerminalRecorder): AgentTool[];
