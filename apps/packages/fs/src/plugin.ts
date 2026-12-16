import {
  definePlugin,
  defineTool,
  z,
  type DefinedToolPlugin,
  type ToolExecutionResult,
} from '@kiriyama-agent/plugin-tool'
import { isIgnoredName } from './ignore'
import { createDirectory, readTextFile, removeEntry, writeTextFile } from './operations'
import { normalizePath } from './paths'
import { getFileSystem } from './provider'

export interface FsPluginConfig extends Record<string, unknown> {
  maxReadChars?: number
  maxListedEntries?: number
}

const DEFAULT_MAX_READ_CHARS = 6_000
const DEFAULT_MAX_LISTED_ENTRIES = 200

function positiveInt(value: unknown, fallback: number): number {
  return typeof value === 'number' && Number.isFinite(value) && value > 0
    ? Math.floor(value)
    : fallback
}

async function readPrevious(path: string): Promise<string> {
  const fs = await getFileSystem()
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

export const listDirTool = defineTool<
  { path: z.ZodOptional<z.ZodString> },
  FsPluginConfig
>({
  name: 'list_dir',
  description:
    'List the direct children of a directory in the user workspace. Directories are suffixed with "/". ' +
    'Dependency and build folders (node_modules, .git, dist …) are hidden. Use "/" to list the workspace root.',
  parameters: z
    .object({
      path: z
        .string()
        .optional()
        .describe('Absolute workspace path such as "/" or "/src". Defaults to "/".'),
    })
    .strict(),
  async execute(args, context) {
    const fs = await getFileSystem()
    const path = normalizePath(args.path ?? '/')
    const limit = positiveInt(context.config.maxListedEntries, DEFAULT_MAX_LISTED_ENTRIES)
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

export const readFileTool = defineTool<{ path: z.ZodString }, FsPluginConfig>({
  name: 'read_file',
  description:
    'Read a UTF-8 text file from the user workspace. Returns the raw content with a one-line header.',
  parameters: z
    .object({
      path: z.string().min(1).describe('Absolute workspace path, e.g. "/README.md".'),
    })
    .strict(),
  async execute(args, context) {
    const fs = await getFileSystem()
    const path = normalizePath(args.path)
    const maxChars = positiveInt(context.config.maxReadChars, DEFAULT_MAX_READ_CHARS)
    const text = await readTextFile(fs, path)
    const lineCount = text.split('\n').length

    if (text.length <= maxChars) {
      return `${path} · ${lineCount} lines\n\n${text}`
    }

    const hidden = text.length - maxChars
    return `${path} · ${lineCount} lines · truncated\n\n${text.slice(0, maxChars)}\n… [${hidden} more chars]`
  },
})

export const writeFileTool = defineTool<
  { path: z.ZodString; content: z.ZodString },
  FsPluginConfig
>({
  name: 'write_file',
  description:
    'Overwrite a file with the given text, creating it if missing. The parent directory must already exist. ' +
    'This replaces the whole file — use edit_file for partial changes.',
  parameters: z
    .object({
      path: z.string().min(1).describe('Absolute workspace path, e.g. "/src/main.ts".'),
      content: z.string().describe('Full new file content.'),
    })
    .strict(),
  async execute(args): Promise<ToolExecutionResult> {
    const fs = await getFileSystem()
    const path = normalizePath(args.path)
    const before = await readPrevious(path)

    await writeTextFile(fs, path, args.content)

    const verb = before === '' ? 'Created' : 'Wrote'
    return {
      content: `${verb} ${path} (${args.content.split('\n').length} lines, ${args.content.length} chars).`,
      change: before === args.content ? undefined : { path, before, after: args.content },
    }
  },
})

export const editFileTool = defineTool<
  {
    path: z.ZodString
    old_string: z.ZodString
    new_string: z.ZodString
    replace_all: z.ZodOptional<z.ZodBoolean>
  },
  FsPluginConfig
>({
  name: 'edit_file',
  description:
    'Replace an exact snippet in a file. old_string must match the file byte for byte, including indentation.',
  parameters: z
    .object({
      path: z.string().min(1).describe('Absolute workspace path.'),
      old_string: z.string().min(1).describe('Exact existing text to replace.'),
      new_string: z.string().describe('Replacement text. Empty string deletes the snippet.'),
      replace_all: z
        .boolean()
        .optional()
        .describe('Replace every occurrence instead of requiring a unique match. Defaults to false.'),
    })
    .strict(),
  async execute(args): Promise<ToolExecutionResult> {
    const fs = await getFileSystem()
    const path = normalizePath(args.path)
    const replaceAll = args.replace_all === true

    const before = await readTextFile(fs, path)
    const matches = countOccurrences(before, args.old_string)

    if (matches === 0) {
      throw new Error(
        `在 ${path} 里找不到 old_string。先用 read_file 看实际内容（缩进、空行、引号都要一致），再重试。`
      )
    }
    if (matches > 1 && !replaceAll) {
      throw new Error(
        `old_string 在 ${path} 里出现了 ${matches} 次。请补上前后文让它唯一，或把 replace_all 设为 true。`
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

export const createDirTool = defineTool<{ path: z.ZodString }, FsPluginConfig>({
  name: 'create_dir',
  description:
    'Create a directory, including any missing parents. Existing directories are not an error.',
  parameters: z
    .object({
      path: z.string().min(1).describe('Absolute workspace path, e.g. "/src/components".'),
    })
    .strict(),
  async execute(args) {
    const fs = await getFileSystem()
    const path = normalizePath(args.path)
    if (!(await fs.exists(path))) await createDirectory(fs, path)
    return `Directory ${path} is ready.`
  },
})

export const deleteEntryTool = defineTool<{ path: z.ZodString }, FsPluginConfig>({
  name: 'delete_entry',
  description:
    'Delete a file or a directory. Directories are removed together with everything inside them.',
  parameters: z
    .object({
      path: z.string().min(1).describe('Absolute workspace path to delete.'),
    })
    .strict(),
  async execute(args): Promise<ToolExecutionResult> {
    const fs = await getFileSystem()
    const path = normalizePath(args.path)
    const isDirectory = await fs.isDir(path)
    const before = isDirectory ? '' : await readPrevious(path)

    await removeEntry(fs, path)
    return {
      content: `Deleted ${path}.`,
      change: isDirectory ? undefined : { path, before, after: '' },
    }
  },
})

export const fsPlugin: DefinedToolPlugin<FsPluginConfig> = definePlugin<FsPluginConfig>({
  manifest: {
    id: 'com.kiriyama.fs',
    name: 'Workspace Filesystem Core',
    version: '1.0.0',
    description:
      'Core workspace filesystem port & tools (list, read, write, edit, mkdir, delete). Required prerequisite for backend plugins such as fs-node.',
    icon: 'icon.svg',
    author: 'Kiriyama Agent',
    runtime: 'browser',
    platforms: ['desktop', 'browser'],
    appIds: ['remote-agent'],
    config: [
      {
        key: 'maxReadChars',
        label: 'Max Read Characters',
        type: 'number',
        required: false,
        defaultValue: DEFAULT_MAX_READ_CHARS,
      },
      {
        key: 'maxListedEntries',
        label: 'Max Listed Entries',
        type: 'number',
        required: false,
        defaultValue: DEFAULT_MAX_LISTED_ENTRIES,
      },
    ],
  },
  tools: [
    listDirTool,
    readFileTool,
    writeFileTool,
    editFileTool,
    createDirTool,
    deleteEntryTool,
  ],
})

export default fsPlugin
