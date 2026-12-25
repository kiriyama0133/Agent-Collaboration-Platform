import { definePlugin, defineTool, z, type DefinedPlugin } from '@kiriyama-agent/plugin-tool'
import { useAgentWorkspace } from '../composables/useAgentWorkspace'

export const OPEN_FILE_TOOL_NAME = 'open_file'

/**
 * remote-Agent 内置 IDE 编辑器工具插件（`com.kiriyama.agent-editor`）：
 * 暴露 `open_file` 工具，让 Agent 可以直接在 Monaco 编辑器中为用户打开指定工作区文件并定位行号。
 */
export function createEditorPlugin(projectId: () => string | undefined): DefinedPlugin {
  const openFileTool = defineTool({
    name: OPEN_FILE_TOOL_NAME,
    description:
      'Open a workspace file directly in the user IDE editor (Monaco), expand its parent folders in the file tree, ' +
      'optionally jump the cursor to a specific 1-based line number, and focus the editor so the user can view or write code immediately.',
    parameters: z
      .object({
        path: z
          .string()
          .min(1)
          .describe('File path relative to the workspace root, e.g. "interview/q01-debounce.ts" or "/src/App.vue".'),
        line: z
          .number()
          .int()
          .positive()
          .optional()
          .describe('Optional 1-based line number to scroll to and place the cursor on.'),
      })
      .strict(),
    async execute(args) {
      if (!projectId()) {
        throw new Error('没有打开的 agent 项目，无法在编辑器中打开文件')
      }

      const cleaned = args.path.trim().replace(/\\/g, '/').replace(/^\.\//, '')
      const normalized = cleaned.startsWith('/') ? cleaned : `/${cleaned}`

      const workspace = useAgentWorkspace()
      const opened = await workspace.revealAndOpenFile(normalized, args.line)
      if (!opened) {
        const detail = workspace.errorDetail.value
        throw new Error(detail ? `无法打开文件 ${normalized}：${detail}` : `无法打开文件 ${normalized}，请确认文件路径是否存在`)
      }

      return args.line
        ? `已在 IDE 编辑器中打开 ${normalized} 并定位到第 ${args.line} 行。`
        : `已在 IDE 编辑器中打开 ${normalized}。`
    },
  })

  return definePlugin({
    manifest: {
      id: 'com.kiriyama.agent-editor',
      name: 'Agent IDE Editor Tools',
      version: '1.0.0',
      description: 'remote-Agent 内置编辑器交互工具，支持在 Monaco 中打开并定位文件',
      runtime: 'browser',
      platforms: ['desktop', 'browser'],
      appIds: ['remote-agent'],
      config: [],
    },
    tools: [openFileTool],
  })
}
