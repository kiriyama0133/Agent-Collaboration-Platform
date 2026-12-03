import { createDirectory, readTextFile, removeEntry, writeTextFile } from '../operations'
import { isIgnoredName } from '../ignore'
import { normalizePath } from '../paths'
import { getFileSystem } from '../provider'
import type { AgentTool, AgentToolOutcome } from '@agent/tools'

// 目录可能有几千个文件，一次全吐给模型既贵又没用
const MaxListedEntries = 200

// 后端还会再按 8000 字符剪一次。这里提前截断是为了在话说完之前就把「后面还有」讲清楚，
// 否则模型会把半截代码当成完整文件
const MaxReadChars = 6_000

const listDir: AgentTool = {
  definition: {
    name: 'list_dir',
    description:
      'List the direct children of a directory in the user workspace. Directories are suffixed with "/". ' +
      'Dependency and build folders (node_modules, .git, dist …) are hidden. Use "/" to list the workspace root.',
    parameters: {
      type: 'object',
      properties: {
        path: {
          type: 'string',
          description: 'Absolute workspace path such as "/" or "/src". Defaults to "/".',
        },
      },
      additionalProperties: false,
    },
  },
  async execute(args) {
    const fs = await getFileSystem()
    const path = normalizePath(typeof args.path === 'string' ? args.path : '/')
    const all = await fs.readdirEntries(path)
    const visible = all.filter((entry) => !isIgnoredName(entry.name))

    if (visible.length === 0) return `${path} is empty.`

    const shown = visible.slice(0, MaxListedEntries)
    const sorted = shown
      .map((entry) => (entry.type === 'directory' ? `${entry.name}/` : entry.name))
      .toSorted((left, right) => {
        const leftDir = left.endsWith('/')
        const rightDir = right.endsWith('/')
        if (leftDir !== rightDir) return leftDir ? -1 : 1
        return left.localeCompare(right, undefined, { numeric: true })
      })

    const header = `${path} (${visible.length} ${visible.length === 1 ? 'entry' : 'entries'})`
    const hidden = visible.length - shown.length
    // 被规则剪掉的那部分要说一声，否则模型看见 "3 entries" 会以为目录真的就这么多
    const skipped = all.length - visible.length
    const footer = [
      hidden > 0 ? `\n… ${hidden} more entries not listed` : '',
      skipped > 0 ? `\n… ${skipped} dependency/build entries hidden` : '',
    ].join('')

    return `${header}\n${sorted.join('\n')}${footer}`
  },
}

const readFile: AgentTool = {
  definition: {
    name: 'read_file',
    description: 'Read a UTF-8 text file from the user workspace. Returns the raw content with a one-line header.',
    parameters: {
      type: 'object',
      properties: {
        path: { type: 'string', description: 'Absolute workspace path, e.g. "/README.md".' },
      },
      required: ['path'],
      additionalProperties: false,
    },
  },
  async execute(args) {
    const fs = await getFileSystem()
    const path = normalizePath(String(args.path ?? ''))
    const text = await readTextFile(fs, path)

    const lineCount = text.split('\n').length

    if (text.length <= MaxReadChars) {
      return `${path} · ${lineCount} lines\n\n${text}`
    }

    const hidden = text.length - MaxReadChars
    return `${path} · ${lineCount} lines · truncated\n\n${text.slice(0, MaxReadChars)}\n… [${hidden} more chars]`
  },
}

/** 文件不存在时按空文件算：write_file 本来就负责创建 */
async function readPrevious(path: string): Promise<string> {
  const fs = await getFileSystem()
  if (!(await fs.exists(path))) return ''
  if (await fs.isDir(path)) return ''

  try {
    return await readTextFile(fs, path)
  } catch {
    // 二进制/非 UTF-8 读不出来，diff 就没得显示，不能因此让写入失败
    return ''
  }
}

const writeFile: AgentTool = {
  definition: {
    name: 'write_file',
    description:
      'Overwrite a file with the given text, creating it if missing. The parent directory must already exist. ' +
      'This replaces the whole file — use edit_file for partial changes.',
    parameters: {
      type: 'object',
      properties: {
        path: { type: 'string', description: 'Absolute workspace path, e.g. "/src/main.ts".' },
        content: { type: 'string', description: 'Full new file content.' },
      },
      required: ['path', 'content'],
      additionalProperties: false,
    },
  },
  async execute(args): Promise<AgentToolOutcome> {
    const fs = await getFileSystem()
    const path = normalizePath(String(args.path ?? ''))
    const content = typeof args.content === 'string' ? args.content : ''
    const before = await readPrevious(path)

    await writeTextFile(fs, path, content)

    const verb = before === '' ? 'Created' : 'Wrote'
    return {
      content: `${verb} ${path} (${content.split('\n').length} lines, ${content.length} chars).`,
      // 内容一致就不产生 diff：重复写入很常见，给用户看一个空 diff 是噪音
      change: before === content ? undefined : { path, before, after: content },
    }
  },
}

/** 只替换字面量，不解释正则；`split/join` 顺带免疫 `$&` 这类替换占位符 */
function countOccurrences(text: string, needle: string): number {
  let count = 0
  let index = text.indexOf(needle)

  while (index !== -1) {
    count += 1
    index = text.indexOf(needle, index + needle.length)
  }

  return count
}

const editFile: AgentTool = {
  definition: {
    name: 'edit_file',
    description:
      'Replace an exact snippet in a file. old_string must match the file byte for byte, including indentation. ' +
      'It must be unique in the file — include surrounding lines to disambiguate, or set replace_all. ' +
      'Read the file first; guessing the indentation will fail.',
    parameters: {
      type: 'object',
      properties: {
        path: { type: 'string', description: 'Absolute workspace path.' },
        old_string: { type: 'string', description: 'Exact existing text to replace, without line-number prefixes.' },
        new_string: { type: 'string', description: 'Replacement text. Empty string deletes the snippet.' },
        replace_all: {
          type: 'boolean',
          description: 'Replace every occurrence instead of requiring a unique match. Defaults to false.',
        },
      },
      required: ['path', 'old_string', 'new_string'],
      additionalProperties: false,
    },
  },
  async execute(args): Promise<AgentToolOutcome> {
    const fs = await getFileSystem()
    const path = normalizePath(String(args.path ?? ''))
    const oldString = typeof args.old_string === 'string' ? args.old_string : ''
    const newString = typeof args.new_string === 'string' ? args.new_string : ''
    const replaceAll = args.replace_all === true

    if (oldString === '') throw new Error('old_string 不能为空：要创建文件请用 write_file')

    const before = await readTextFile(fs, path)
    const matches = countOccurrences(before, oldString)

    if (matches === 0) {
      throw new Error(
        `在 ${path} 里找不到 old_string。先用 read_file 看实际内容（缩进、空行、引号都要一致），再重试。`
      )
    }

    // 多处匹配时「猜一处替换」会悄悄改错地方，必须让模型自己收窄
    if (matches > 1 && !replaceAll) {
      throw new Error(
        `old_string 在 ${path} 里出现了 ${matches} 次。请补上前后文让它唯一，或把 replace_all 设为 true。`
      )
    }

    const after = replaceAll ? before.split(oldString).join(newString) : before.replace(oldString, newString)

    if (after === before) return { content: `${path} 内容未变化。` }

    await writeTextFile(fs, path, after)

    const touched = replaceAll ? matches : 1
    return {
      content: `Replaced ${touched} occurrence${touched === 1 ? '' : 's'} in ${path} (${after.split('\n').length} lines).`,
      change: { path, before, after },
    }
  },
}

const createDir: AgentTool = {
  definition: {
    name: 'create_dir',
    description: 'Create a directory, including any missing parents. Existing directories are not an error.',
    parameters: {
      type: 'object',
      properties: {
        path: { type: 'string', description: 'Absolute workspace path, e.g. "/src/components".' },
      },
      required: ['path'],
      additionalProperties: false,
    },
  },
  async execute(args) {
    const fs = await getFileSystem()
    const path = normalizePath(String(args.path ?? ''))

    if (!(await fs.exists(path))) await createDirectory(fs, path)

    return `Directory ${path} is ready.`
  },
}

const deleteEntry: AgentTool = {
  definition: {
    name: 'delete_entry',
    description: 'Delete a file or a directory. Directories are removed together with everything inside them.',
    parameters: {
      type: 'object',
      properties: {
        path: { type: 'string', description: 'Absolute workspace path to delete.' },
      },
      required: ['path'],
      additionalProperties: false,
    },
  },
  async execute(args): Promise<AgentToolOutcome> {
    const fs = await getFileSystem()
    const path = normalizePath(String(args.path ?? ''))
    const isDirectory = await fs.isDir(path)
    const before = isDirectory ? '' : await readPrevious(path)

    await removeEntry(fs, path)

    return {
      content: `Deleted ${path}.`,
      // 目录里可能有成百个文件，没法用单个 diff 表达，交给文件树刷新去反映
      change: isDirectory ? undefined : { path, before, after: '' },
    }
  },
}

/** 写操作会改用户数据：只读模式只给这两个，要开写必须显式传 'readwrite' */
export type ToolAccess = 'readonly' | 'readwrite'

export function createFileSystemTools(access: ToolAccess = 'readonly'): AgentTool[] {
  return access === 'readwrite'
    ? [listDir, readFile, writeFile, editFile, createDir, deleteEntry]
    : [listDir, readFile]
}
