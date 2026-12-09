import {
  definePlugin,
  defineTool,
  generatePluginGuid,
  z,
  type DefinedToolPlugin,
  type PluginDependency,
  type PluginManifest,
} from '@kiriyama-agent/tool-sdk'

export interface FsNodePluginConfig extends Record<string, unknown> {
  rootDir?: string
  maxReadChars?: number
  maxListedEntries?: number
}

export const FS_NODE_LIST_DIR_SCHEMA = z
  .object({
    path: z
      .string()
      .optional()
      .describe('Absolute workspace path such as "/" or "/src". Defaults to "/".'),
  })
  .strict()

export const FS_NODE_READ_FILE_SCHEMA = z
  .object({
    path: z.string().min(1).describe('Absolute workspace path, e.g. "/README.md".'),
  })
  .strict()

export const FS_NODE_WRITE_FILE_SCHEMA = z
  .object({
    path: z.string().min(1).describe('Absolute workspace path, e.g. "/src/main.ts".'),
    content: z.string().describe('Full new file content.'),
  })
  .strict()

export const FS_NODE_EDIT_FILE_SCHEMA = z
  .object({
    path: z.string().min(1).describe('Absolute workspace path.'),
    old_string: z.string().min(1).describe('Exact existing text to replace.'),
    new_string: z.string().describe('Replacement text. Empty string deletes the snippet.'),
    replace_all: z
      .boolean()
      .optional()
      .describe('Replace every occurrence instead of requiring a unique match. Defaults to false.'),
  })
  .strict()

export const FS_NODE_CREATE_DIR_SCHEMA = z
  .object({
    path: z.string().min(1).describe('Absolute workspace path, e.g. "/src/components".'),
  })
  .strict()

export const FS_NODE_DELETE_ENTRY_SCHEMA = z
  .object({
    path: z.string().min(1).describe('Absolute workspace path to delete.'),
  })
  .strict()

export const FS_CORE_DEPENDENCY: PluginDependency = {
  id: 'com.kiriyama.fs',
  guid: generatePluginGuid('com.kiriyama.fs', '1.0.0'),
  name: 'Workspace Filesystem Core',
  version: '1.0.0',
}

export const FS_NODE_MANIFEST_META = {
  id: 'com.kiriyama.fs-node',
  name: 'Node Local Filesystem',
  version: '1.0.0',
  description:
    'Desktop Node.js local filesystem plugin (list, read, write, edit, mkdir, delete) confined safely inside the active project workspace.',
  icon: 'icon.svg',
  author: 'Kiriyama Agent',
  runtime: 'native' as const,
  platforms: ['desktop'] as PluginManifest['platforms'],
  appIds: ['remote-agent'] as PluginManifest['appIds'],
  dependencies: [FS_CORE_DEPENDENCY] as PluginManifest['dependencies'],
  config: [
    {
      key: 'rootDir',
      label: 'Default Workspace Root',
      type: 'string' as const,
      required: false,
      description: 'Fallback local directory when the host does not pass workspaceDir.',
      placeholder: 'E:\\Workspace',
    },
    {
      key: 'maxReadChars',
      label: 'Max Read Characters',
      type: 'number' as const,
      required: false,
      defaultValue: 6000,
    },
    {
      key: 'maxListedEntries',
      label: 'Max Listed Entries',
      type: 'number' as const,
      required: false,
      defaultValue: 200,
    },
  ],
}

function desktopOnlyError(toolName: string): never {
  throw new Error(`Tool "${toolName}" requires Desktop Node runtime and cannot execute in browser.`)
}

/**
 * 浏览器安全描述符（零 node:* 依赖）：供 `remote-Tools` 工具市场展示插件元信息与配置项。
 * 真实执行由桌面端主进程加载打包后的 `tools/index.cjs` 完成。
 */
export const fsNodePluginDescriptor: DefinedToolPlugin<FsNodePluginConfig> =
  definePlugin<FsNodePluginConfig>({
    manifest: FS_NODE_MANIFEST_META,
    tools: [
      defineTool({
        name: 'fs_node_list_dir',
        description:
          'List direct children of a directory inside the local Node workspace (skips node_modules/.git/dist).',
        parameters: FS_NODE_LIST_DIR_SCHEMA,
        execute: () => desktopOnlyError('fs_node_list_dir'),
      }),
      defineTool({
        name: 'fs_node_read_file',
        description: 'Read a UTF-8 text file from the local Node workspace.',
        parameters: FS_NODE_READ_FILE_SCHEMA,
        execute: () => desktopOnlyError('fs_node_read_file'),
      }),
      defineTool({
        name: 'fs_node_write_file',
        description: 'Create or overwrite a UTF-8 text file in the local Node workspace.',
        parameters: FS_NODE_WRITE_FILE_SCHEMA,
        execute: () => desktopOnlyError('fs_node_write_file'),
      }),
      defineTool({
        name: 'fs_node_edit_file',
        description: 'Replace an exact text snippet inside a file in the local Node workspace.',
        parameters: FS_NODE_EDIT_FILE_SCHEMA,
        execute: () => desktopOnlyError('fs_node_edit_file'),
      }),
      defineTool({
        name: 'fs_node_create_dir',
        description: 'Create a directory (including missing parents) in the local Node workspace.',
        parameters: FS_NODE_CREATE_DIR_SCHEMA,
        execute: () => desktopOnlyError('fs_node_create_dir'),
      }),
      defineTool({
        name: 'fs_node_delete_entry',
        description: 'Delete a file or directory recursively in the local Node workspace.',
        parameters: FS_NODE_DELETE_ENTRY_SCHEMA,
        execute: () => desktopOnlyError('fs_node_delete_entry'),
      }),
    ],
  })
