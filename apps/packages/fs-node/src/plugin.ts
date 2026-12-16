import {
  createDirectory,
  isIgnoredName,
  normalizePath,
  readTextFile,
  removeEntry,
  writeTextFile,
} from '@agent/fs'
import {
  definePlugin,
  defineTool,
  type ToolContext,
  type ToolExecutionResult,
} from '@kiriyama-agent/plugin-tool'
import { createNodeFileSystem } from './file-system'
import {
  FS_NODE_CREATE_DIR_SCHEMA,
  FS_NODE_DELETE_ENTRY_SCHEMA,
  FS_NODE_EDIT_FILE_SCHEMA,
  FS_NODE_LIST_DIR_SCHEMA,
  FS_NODE_MANIFEST_META,
  FS_NODE_READ_FILE_SCHEMA,
  FS_NODE_WRITE_FILE_SCHEMA,
  type FsNodePluginConfig,
} from './plugin-manifest'

const DEFAULT_MAX_READ_CHARS = 6_000
const DEFAULT_MAX_LISTED_ENTRIES = 200

function resolveRoot(context: ToolContext<FsNodePluginConfig>): string {
  const candidate =
    context.workspaceDir?.trim() ||
    (typeof context.config.rootDir === 'string' ? context.config.rootDir.trim() : '')
  if (!candidate) {
    throw new Error(
      'fs-node 插件未获取到工作区根目录：请打开一个本地项目，或在插件配置中填写 rootDir。'
    )
  }
  return candidate
}

function positiveInt(value: unknown, fallback: number): number {
  return typeof value === 'number' && Number.isFinite(value) && value > 0
    ? Math.floor(value)
    : fallback
}

async function readPrevious(root: string, path: string): Promise<string> {
  const fs = createNodeFileSystem(root)
  if (!(await fs.exists(path)) || (await fs.isDir(path))) return ''
  try {
    return await readTextFile(fs, path)
  } catch {
    return ''
  }
}

function countOccurrences(text: string, needle: string): number {
  let count = 0
  let index = text.indexOf(needle)
  while (index !== -1) {
    count += 1
    index = text.indexOf(needle, index + needle.length)
  }
  return count
}

export const fsNodeListDirTool = defineTool<
  typeof FS_NODE_LIST_DIR_SCHEMA.shape,
  FsNodePluginConfig
>({
  name: 'fs_node_list_dir',
  description:
    'List direct children of a directory inside the local Node workspace (skips node_modules/.git/dist).',
  parameters: FS_NODE_LIST_DIR_SCHEMA,
  async execute(args, context) {
    const root = resolveRoot(context)
    const fs = createNodeFileSystem(root)
    const path = normalizePath(args.path ?? '/')
    const limit = positiveInt(context.config.maxListedEntries, DEFAULT_MAX_LISTED_ENTRIES)

    context.logger.info(`list_dir ${path}`)
    const all = await fs.readdirEntries(path)
    const visible = all.filter((entry) => !isIgnoredName(entry.name))
    if (visible.length === 0) return `${path} is empty.`

    const shown = visible.slice(0, limit)
    const sorted = shown
      .map((entry) => (entry.type === 'directory' ? `${entry.name}/` : entry.name))
      .toSorted((left, right) => {
        const leftDir = left.endsWith('/')
        const rightDir = right.endsWith('/')
        if (leftDir !== rightDir) return leftDir ? -1 : 1
        return left.localeCompare(right, undefined, { numeric: true })
      })

    const hidden = visible.length - shown.length
    const skipped = all.length - visible.length
    const footer = [
      hidden > 0 ? `\n… ${hidden} more entries not listed` : '',
      skipped > 0 ? `\n… ${skipped} dependency/build entries hidden` : '',
    ].join('')

    return `${path} (${visible.length} ${visible.length === 1 ? 'entry' : 'entries'})\n${sorted.join('\n')}${footer}`
  },
})

export const fsNodeReadFileTool = defineTool<
  typeof FS_NODE_READ_FILE_SCHEMA.shape,
  FsNodePluginConfig
>({
  name: 'fs_node_read_file',
  description: 'Read a UTF-8 text file from the local Node workspace.',
  parameters: FS_NODE_READ_FILE_SCHEMA,
  async execute(args, context) {
    const root = resolveRoot(context)
    const fs = createNodeFileSystem(root)
    const path = normalizePath(args.path)
    const maxChars = positiveInt(context.config.maxReadChars, DEFAULT_MAX_READ_CHARS)

    context.logger.info(`read_file ${path}`)
    const text = await readTextFile(fs, path)
    const lineCount = text.split('\n').length

    if (text.length <= maxChars) {
      return `${path} · ${lineCount} lines\n\n${text}`
    }

    const hidden = text.length - maxChars
    return `${path} · ${lineCount} lines · truncated\n\n${text.slice(0, maxChars)}\n… [${hidden} more chars]`
  },
})

export const fsNodeWriteFileTool = defineTool<
  typeof FS_NODE_WRITE_FILE_SCHEMA.shape,
  FsNodePluginConfig
>({
  name: 'fs_node_write_file',
  description: 'Create or overwrite a UTF-8 text file in the local Node workspace.',
  parameters: FS_NODE_WRITE_FILE_SCHEMA,
  async execute(args, context): Promise<ToolExecutionResult> {
    const root = resolveRoot(context)
    const fs = createNodeFileSystem(root)
    const path = normalizePath(args.path)
    const before = await readPrevious(root, path)

    context.logger.info(`write_file ${path}`)
    await writeTextFile(fs, path, args.content)

    const verb = before === '' ? 'Created' : 'Wrote'
    return {
      content: `${verb} ${path} (${args.content.split('\n').length} lines, ${args.content.length} chars).`,
      change: before === args.content ? undefined : { path, before, after: args.content },
    }
  },
})

export const fsNodeEditFileTool = defineTool<
  typeof FS_NODE_EDIT_FILE_SCHEMA.shape,
  FsNodePluginConfig
>({
  name: 'fs_node_edit_file',
  description: 'Replace an exact text snippet inside a file in the local Node workspace.',
  parameters: FS_NODE_EDIT_FILE_SCHEMA,
  async execute(args, context): Promise<ToolExecutionResult> {
    const root = resolveRoot(context)
    const fs = createNodeFileSystem(root)
    const path = normalizePath(args.path)
    const replaceAll = args.replace_all === true

    context.logger.info(`edit_file ${path}`)
    const before = await readTextFile(fs, path)
    const matches = countOccurrences(before, args.old_string)

    if (matches === 0) {
      throw new Error(`在 ${path} 里找不到 old_string，请先用 fs_node_read_file 确认实际内容。`)
    }
    if (matches > 1 && !replaceAll) {
      throw new Error(
        `old_string 在 ${path} 中出现了 ${matches} 次，请补充前后文使其唯一或设置 replace_all=true。`
      )
    }

    const after = replaceAll
      ? before.split(args.old_string).join(args.new_string)
      : before.replace(args.old_string, args.new_string)

    if (after === before) return { content: `${path} 内容未变化。` }

    await writeTextFile(fs, path, after)
    const touched = replaceAll ? matches : 1
    return {
      content: `Replaced ${touched} occurrence${touched === 1 ? '' : 's'} in ${path} (${after.split('\n').length} lines).`,
      change: { path, before, after },
    }
  },
})

export const fsNodeCreateDirTool = defineTool<
  typeof FS_NODE_CREATE_DIR_SCHEMA.shape,
  FsNodePluginConfig
>({
  name: 'fs_node_create_dir',
  description: 'Create a directory (including missing parents) in the local Node workspace.',
  parameters: FS_NODE_CREATE_DIR_SCHEMA,
  async execute(args, context) {
    const root = resolveRoot(context)
    const fs = createNodeFileSystem(root)
    const path = normalizePath(args.path)

    context.logger.info(`create_dir ${path}`)
    if (!(await fs.exists(path))) {
      await createDirectory(fs, path)
    }
    return `Directory ${path} is ready.`
  },
})

export const fsNodeDeleteEntryTool = defineTool<
  typeof FS_NODE_DELETE_ENTRY_SCHEMA.shape,
  FsNodePluginConfig
>({
  name: 'fs_node_delete_entry',
  description: 'Delete a file or directory recursively in the local Node workspace.',
  parameters: FS_NODE_DELETE_ENTRY_SCHEMA,
  async execute(args, context): Promise<ToolExecutionResult> {
    const root = resolveRoot(context)
    const fs = createNodeFileSystem(root)
    const path = normalizePath(args.path)
    const isDirectory = await fs.isDir(path)
    const before = isDirectory ? '' : await readPrevious(root, path)

    context.logger.info(`delete_entry ${path}`)
    await removeEntry(fs, path)
    return {
      content: `Deleted ${path}.`,
      change: isDirectory ? undefined : { path, before, after: '' },
    }
  },
})

export const fsNodePlugin = definePlugin<FsNodePluginConfig>({
  manifest: FS_NODE_MANIFEST_META,
  tools: [
    fsNodeListDirTool,
    fsNodeReadFileTool,
    fsNodeWriteFileTool,
    fsNodeEditFileTool,
    fsNodeCreateDirTool,
    fsNodeDeleteEntryTool,
  ],
})

export default fsNodePlugin
