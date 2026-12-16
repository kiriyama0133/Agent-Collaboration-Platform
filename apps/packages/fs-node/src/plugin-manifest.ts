import {
  generatePluginGuid,
  z,
  type PluginDependency,
  type PluginManifest,
} from '@kiriyama-agent/plugin-tool'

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
  runtime: 'node' as const,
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
