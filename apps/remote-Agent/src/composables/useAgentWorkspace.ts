import { computed, ref } from 'vue'
import {
  FileSystemError,
  createDirectory,
  createFile,
  entryExists,
  getFileSystem,
  joinPath,
  parentPath,
  readTextFile,
  readTree,
  removeEntry,
  writeTextFile,
  type FileNode,
  type FileSystemErrorCode,
} from '@agent/fs'
import type { FileTreeMove } from '@agent/design-system'
import type { AgentFileChange } from '@agent/fs/tools'

const LANGUAGE_BY_EXTENSION: Record<string, string> = {
  ts: 'typescript',
  mts: 'typescript',
  tsx: 'typescript',
  js: 'javascript',
  mjs: 'javascript',
  jsx: 'javascript',
  json: 'json',
  md: 'markdown',
  markdown: 'markdown',
  css: 'css',
  scss: 'scss',
  less: 'less',
  html: 'html',
  htm: 'html',
  vue: 'html',
  sh: 'shell',
  bash: 'shell',
  py: 'python',
  cs: 'csharp',
  go: 'go',
  rs: 'rust',
  java: 'java',
  sql: 'sql',
  yml: 'yaml',
  yaml: 'yaml',
  toml: 'ini',
  xml: 'xml',
  txt: 'plaintext',
}

const ERROR_KEY_BY_CODE: Partial<Record<FileSystemErrorCode, string>> = {
  invalid_path: 'agent.error.invalidPath',
  not_found: 'agent.error.notFound',
  already_exists: 'agent.error.exists',
  not_a_file: 'agent.error.notFile',
  not_a_directory: 'agent.error.notDirectory',
  not_empty: 'agent.error.notEmpty',
  permission_denied: 'agent.error.denied',
  quota_exceeded: 'agent.error.quota',
  storage_unavailable: 'agent.error.unavailable',
}

const WELCOME_PATH = '/README.md'
const WELCOME_CONTENT = `# Agent 工作区

这个目录存在浏览器的 OPFS（Origin Private File System）里，刷新页面不会丢。

- 左侧是文件树，右侧是编辑器
- \`Ctrl/Cmd + S\` 保存当前文件
- 这些文件之后会作为 agent 的工作目录，工具可以直接读写它们
`

export function languageOf(name: string): string {
  const dot = name.lastIndexOf('.')
  if (dot <= 0) return 'plaintext'
  return LANGUAGE_BY_EXTENSION[name.slice(dot + 1).toLowerCase()] ?? 'plaintext'
}

function findNode(nodes: FileNode[], path: string): FileNode | undefined {
  for (const node of nodes) {
    if (node.path === path) return node
    if (node.children) {
      const hit = findNode(node.children, path)
      if (hit) return hit
    }
  }
  return undefined
}

/** 新建项挂在当前选中的目录下；选中的是文件就挂到它所在目录 */
function directoryOf(nodes: FileNode[], activePath?: string): string {
  if (!activePath) return '/'
  return findNode(nodes, activePath)?.type === 'directory' ? activePath : parentPath(activePath)
}

/** 从根到父目录逐级展开，用来看见 agent 新建的文件 */
function ancestorsOf(path: string): string[] {
  const segments = path.split('/').filter(Boolean)
  const directories = ['/']

  for (let index = 0; index < segments.length - 1; index += 1) {
    directories.push(`/${segments.slice(0, index + 1).join('/')}`)
  }

  return directories
}

export function useAgentWorkspace() {
  const nodes = ref<FileNode[]>([])
  const expanded = ref<string[]>([])
  const activePath = ref<string>()
  const content = ref('')
  const savedContent = ref('')
  const busy = ref(false)
  const errorKey = ref<string>()
  const errorDetail = ref<string>()

  const dirty = computed(() => content.value !== savedContent.value)
  const language = computed(() => (activePath.value ? languageOf(activePath.value) : 'plaintext'))
  const activeName = computed(() => activePath.value?.slice(activePath.value.lastIndexOf('/') + 1) ?? '')

  function clearError() {
    errorKey.value = undefined
    errorDetail.value = undefined
  }

  function fail(error: unknown) {
    if (error instanceof FileSystemError) {
      errorKey.value = ERROR_KEY_BY_CODE[error.code] ?? 'agent.error.unknown'
      errorDetail.value = error.message
      return
    }
    errorKey.value = 'agent.error.unknown'
    errorDetail.value = error instanceof Error ? error.message : String(error)
  }

  async function reload() {
    busy.value = true
    try {
      nodes.value = await readTree(await getFileSystem())
      clearError()
    } catch (error) {
      fail(error)
    } finally {
      busy.value = false
    }
  }

  /** 切项目时清空视图：旧项目的节点、展开项和打开的文件不能带进新项目 */
  function reset() {
    nodes.value = []
    expanded.value = []
    activePath.value = undefined
    content.value = ''
    savedContent.value = ''
    clearError()
  }

  /** 首次进入时放一个说明文件，否则空目录配上空编辑器，看着像坏了 */
  async function initialize() {
    try {
      const fs = await getFileSystem()
      if ((await fs.readdir('/')).length === 0) {
        await fs.writeText(WELCOME_PATH, WELCOME_CONTENT)
      }
    } catch (error) {
      fail(error)
    }
    await reload()
    if (!activePath.value) {
      const welcome = findNode(nodes.value, WELCOME_PATH)
      if (welcome) await openFile(WELCOME_PATH)
    }
  }

  async function openFile(path: string) {
    busy.value = true
    try {
      content.value = await readTextFile(await getFileSystem(), path)
      savedContent.value = content.value
      activePath.value = path
      clearError()
    } catch (error) {
      fail(error)
    } finally {
      busy.value = false
    }
  }

  async function saveFile() {
    const path = activePath.value
    if (!path) return false
    busy.value = true
    try {
      await writeTextFile(await getFileSystem(), path, content.value)
      savedContent.value = content.value
      clearError()
      return true
    } catch (error) {
      fail(error)
      return false
    } finally {
      busy.value = false
    }
  }

  async function createEntry(kind: 'file' | 'directory', name: string) {
    const parent = directoryOf(nodes.value, activePath.value)
    const path = joinPath(parent, name)
    busy.value = true
    try {
      const fs = await getFileSystem()
      if (await entryExists(fs, path)) {
        errorKey.value = 'agent.error.exists'
        errorDetail.value = path
        return
      }
      if (kind === 'directory') {
        await createDirectory(fs, path)
      } else {
        await createFile(fs, path)
      }
      expanded.value = [...new Set([...expanded.value, parent])]
      await reload()
      if (kind === 'file') await openFile(path)
      clearError()
    } catch (error) {
      fail(error)
    } finally {
      busy.value = false
    }
  }

  /**
   * 拖拽移动。inside 是放进目标目录，before/after 是移到目标所在目录——
   * 同级排序和跨目录移动都收敛成同一个 rename。
   */
  async function moveEntry(move: FileTreeMove) {
    const parent = move.position === 'inside' ? move.target.path : parentPath(move.target.path)
    const destination = joinPath(parent, move.source.name)

    if (destination === move.source.path) return

    busy.value = true
    try {
      const fs = await getFileSystem()
      if (await entryExists(fs, destination)) {
        errorKey.value = 'agent.error.exists'
        errorDetail.value = destination
        return
      }

      await fs.rename(move.source.path, destination)

      // 打开的文件被移走了，路径得跟着改，否则保存会写回旧位置
      if (activePath.value === move.source.path) {
        activePath.value = destination
      } else if (activePath.value?.startsWith(`${move.source.path}/`)) {
        activePath.value = destination + activePath.value.slice(move.source.path.length)
      }

      expanded.value = [...new Set([...expanded.value, parent])]
      await reload()
      clearError()
    } catch (error) {
      fail(error)
    } finally {
      busy.value = false
    }
  }

  async function deleteEntry(path: string) {
    busy.value = true
    try {
      await removeEntry(await getFileSystem(), path)
      if (activePath.value === path || activePath.value?.startsWith(`${path}/`)) {
        activePath.value = undefined
        content.value = ''
        savedContent.value = ''
      }
      await reload()
      clearError()
    } catch (error) {
      fail(error)
    } finally {
      busy.value = false
    }
  }

  /**
   * agent 落盘后同步视图。只改视图，不再写盘——写操作已经在工具里做完，
   * 这里再写一次只会覆盖掉用户刚敲的内容。
   */
  async function applyExternalChange(change: AgentFileChange) {
    await reload()

    if (change.before === '' && change.after !== '') {
      expanded.value = [...new Set([...expanded.value, ...ancestorsOf(change.path)])]
    }

    if (activePath.value !== change.path) return

    if (change.after === '') {
      // 文件被删了，留在编辑器里会让人以为还能保存
      activePath.value = undefined
      content.value = ''
      savedContent.value = ''
      return
    }

    // 有未保存改动就保留用户的版本，但基线要跟着走：
    // 否则 dirty 会一直是 false，保存时反而把 agent 写的内容又盖回去
    const hadLocalEdits = dirty.value
    savedContent.value = change.after
    if (!hadLocalEdits) content.value = change.after
  }

  return {
    nodes,
    expanded,
    activePath,
    activeName,
    content,
    savedContent,
    dirty,
    language,
    busy,
    errorKey,
    errorDetail,
    initialize,
    reset,
    reload,
    openFile,
    saveFile,
    createEntry,
    moveEntry,
    deleteEntry,
    applyExternalChange,
    clearError,
  }
}
