import { computed, ref } from 'vue'
import {
  FileSystemError,
  copyEntry,
  createDirectory,
  createFile,
  entryExists,
  getFileSystem,
  joinPath,
  parentPath,
  readTextFile,
  readTree,
  removeEntry,
  renameEntry,
  writeTextFile,
  type FileNode,
  type FileSystemErrorCode,
} from '@agent/fs'
import type { FileTreeMove } from '@agent/design-system'
import { detectRuntime } from '@agent/platform'
import type { AgentFileChange } from '@agent/tools'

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

/** 打开着的一个文件。content 与 saved 分开存，标签切走再切回来改动还在 */
export interface OpenFile {
  path: string
  content: string
  saved: string
  pinned: boolean
}

function nameOf(path?: string): string {
  return path ? path.slice(path.lastIndexOf('/') + 1) : ''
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

function pickUniqueName(existingNames: Set<string>, originalName: string, isDirectory: boolean): string {
  if (!existingNames.has(originalName)) return originalName

  const dot = isDirectory ? -1 : originalName.lastIndexOf('.')
  const stem = dot > 0 ? originalName.slice(0, dot) : originalName
  const ext = dot > 0 ? originalName.slice(dot) : ''

  let candidate = `${stem} copy${ext}`
  let index = 2
  while (existingNames.has(candidate)) {
    candidate = `${stem} copy ${index}${ext}`
    index += 1
  }
  return candidate
}

function createAgentWorkspaceState() {
  const nodes = ref<FileNode[]>([])
  const expanded = ref<string[]>([])
  const tabs = ref<OpenFile[]>([])
  const activePath = ref<string>()
  const selectedPath = ref<string>()
  const clipboard = ref<FileNode | null>(null)
  const busy = ref(false)
  const errorKey = ref<string>()
  const errorDetail = ref<string>()

  const activeTab = computed(() => tabs.value.find((tab) => tab.path === activePath.value))
  const activeName = computed(() => nameOf(activePath.value))
  const content = computed({
    get: () => activeTab.value?.content ?? '',
    set: (value: string) => {
      if (activeTab.value) activeTab.value.content = value
    },
  })
  const dirty = computed(() => Boolean(activeTab.value && activeTab.value.content !== activeTab.value.saved))
  const language = computed(() => (activePath.value ? languageOf(activePath.value) : 'plaintext'))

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

  /** 切项目时清空视图：旧项目的节点、展开项和标签不能带进新项目 */
  function reset() {
    nodes.value = []
    expanded.value = []
    tabs.value = []
    activePath.value = undefined
    selectedPath.value = undefined
    clipboard.value = null
    clearError()
  }

  /**
   * 首次进入时放一个说明文件，否则空目录配上空编辑器，看着像坏了。
   * 只在虚拟工作区里这么做：桌面端的目录是用户自己的文件夹，不能往里塞文件。
   */
  async function initialize() {
    try {
      const fs = await getFileSystem()
      const empty = (await fs.readdirEntries('/')).length === 0
      if (empty && detectRuntime().capabilities.storage === 'opfs') {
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
    // 已开着的标签直接切过去：重新读盘会把这标签里没保存的改动冲掉
    if (tabs.value.some((tab) => tab.path === path)) {
      activePath.value = path
      clearError()
      return
    }

    busy.value = true
    try {
      const text = await readTextFile(await getFileSystem(), path)
      tabs.value = [...tabs.value, { path, content: text, saved: text, pinned: false }]
      activePath.value = path
      clearError()
    } catch (error) {
      fail(error)
    } finally {
      busy.value = false
    }
  }

  /** 关标签：只丢视图，磁盘一个字节没动。关掉当前标签就落到右邻，没有右邻落到左邻 */
  function closeFile(path = activePath.value) {
    if (!path) return

    const index = tabs.value.findIndex((tab) => tab.path === path)
    if (index < 0) return

    const rest = tabs.value.filter((tab) => tab.path !== path)
    tabs.value = rest
    if (activePath.value !== path) return

    // 删掉下标 index 之后，原本的右邻正好占到 index
    activePath.value = rest[index]?.path ?? rest[index - 1]?.path
  }

  /** 固定到最左侧。pinned 一律排在数组前面，渲染时按这个顺序分组 */
  function togglePin(path: string) {
    const tab = tabs.value.find((item) => item.path === path)
    if (!tab) return

    tab.pinned = !tab.pinned
    tabs.value = [...tabs.value.filter((item) => item.pinned), ...tabs.value.filter((item) => !item.pinned)]
  }

  async function saveFile() {
    const tab = activeTab.value
    if (!tab) return false
    busy.value = true
    try {
      await writeTextFile(await getFileSystem(), tab.path, tab.content)
      tab.saved = tab.content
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

      // 打开的标签被移走了，路径得跟着改，否则保存会写回旧位置
      tabs.value = tabs.value.map((tab) => {
        if (tab.path === move.source.path) return { ...tab, path: destination }
        if (tab.path.startsWith(`${move.source.path}/`)) {
          return { ...tab, path: destination + tab.path.slice(move.source.path.length) }
        }
        return tab
      })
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

  /** 删目录会连累一批标签，所以不能复用 closeFile——那条是"关一个"的语义 */
  function closeFilesUnder(path: string) {
    const inside = (candidate: string) => candidate === path || candidate.startsWith(`${path}/`)

    const index = tabs.value.findIndex((tab) => inside(tab.path))
    if (index < 0) return

    const rest = tabs.value.filter((tab) => !inside(tab.path))
    tabs.value = rest
    if (activePath.value && !inside(activePath.value)) return

    activePath.value = rest[index]?.path ?? rest[index - 1]?.path
  }

  function rewriteOpenPaths(from: string, to: string) {
    const nextTabs: OpenFile[] = []
    for (const tab of tabs.value) {
      if (tab.path === from) {
        nextTabs.push({ ...tab, path: to })
      } else if (tab.path.startsWith(`${from}/`)) {
        nextTabs.push({ ...tab, path: to + tab.path.slice(from.length) })
      } else {
        nextTabs.push(tab)
      }
    }
    tabs.value = nextTabs

    if (activePath.value === from) {
      activePath.value = to
    } else if (activePath.value?.startsWith(`${from}/`)) {
      activePath.value = to + activePath.value.slice(from.length)
    }

    if (clipboard.value) {
      if (clipboard.value.path === from) {
        clipboard.value = { ...clipboard.value, path: to, name: nameOf(to) }
      } else if (clipboard.value.path.startsWith(`${from}/`)) {
        clipboard.value = {
          ...clipboard.value,
          path: to + clipboard.value.path.slice(from.length),
        }
      }
    }
  }

  function copyNode(node: FileNode) {
    clipboard.value = node
  }

  async function renameNode(path: string, newName: string): Promise<string | null> {
    const trimmed = newName.trim()
    if (!trimmed || trimmed.includes('/') || trimmed.includes('\\')) {
      errorKey.value = 'agent.error.invalidPath'
      errorDetail.value = trimmed
      return null
    }

    const parent = parentPath(path)
    const destination = joinPath(parent, trimmed)
    if (destination === path) return path

    busy.value = true
    try {
      const fs = await getFileSystem()
      if (await entryExists(fs, destination)) {
        errorKey.value = 'agent.error.exists'
        errorDetail.value = destination
        return null
      }

      await renameEntry(fs, path, destination)
      rewriteOpenPaths(path, destination)
      await reload()
      clearError()
      return destination
    } catch (error) {
      fail(error)
      return null
    } finally {
      busy.value = false
    }
  }

  async function pasteNode(targetNode: FileNode | null): Promise<string | null> {
    const source = clipboard.value
    if (!source) return null

    const targetDir = targetNode
      ? targetNode.type === 'directory'
        ? targetNode.path
        : parentPath(targetNode.path)
      : '/'

    busy.value = true
    try {
      const fs = await getFileSystem()
      const entries = await fs.readdirEntries(targetDir)
      const existingNames = new Set(entries.map((entry) => entry.name))
      const uniqueName = pickUniqueName(existingNames, source.name, source.type === 'directory')
      const destination = joinPath(targetDir, uniqueName)

      await copyEntry(fs, source.path, destination)
      expanded.value = [...new Set([...expanded.value, targetDir])]
      await reload()
      clearError()
      return destination
    } catch (error) {
      fail(error)
      return null
    } finally {
      busy.value = false
    }
  }

  async function deleteEntry(path: string): Promise<boolean> {
    busy.value = true
    try {
      await removeEntry(await getFileSystem(), path)
      closeFilesUnder(path)
      if (
        clipboard.value &&
        (clipboard.value.path === path || clipboard.value.path.startsWith(`${path}/`))
      ) {
        clipboard.value = null
      }
      await reload()
      clearError()
      return true
    } catch (error) {
      fail(error)
      return false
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

    // 标签可能没打开也可能不是当前标签，按路径找而不是只看 activePath
    const tab = tabs.value.find((item) => item.path === change.path)
    if (!tab) return

    if (change.after === '') {
      // 文件被删了，留在标签栏里会让人以为还能保存
      closeFile(change.path)
      return
    }

    // 有未保存改动就保留用户的版本，但基线要跟着走：
    // 否则 dirty 会一直是 false，保存时反而把 agent 写的内容又盖回去
    const hadLocalEdits = tab.content !== tab.saved
    tab.saved = change.after
    if (!hadLocalEdits) tab.content = change.after
  }

  /** 展开文件全部祖先目录、高亮文件树节点并在编辑器中打开（供顶部搜索框与面包屑跳转使用） */
  async function revealAndOpenFile(path: string) {
    expanded.value = [...new Set([...expanded.value, ...ancestorsOf(path)])]
    selectedPath.value = path
    await openFile(path)
  }

  /** 在文件树中展开并定位某个目录节点（供顶部面包屑点击目录段使用） */
  function revealDirectory(dirPath: string) {
    const normalized = dirPath.startsWith('/') ? dirPath : `/${dirPath}`
    expanded.value = [...new Set([...expanded.value, ...ancestorsOf(normalized), normalized])]
    selectedPath.value = normalized
  }

  return {
    nodes,
    expanded,
    tabs,
    activePath,
    selectedPath,
    activeName,
    clipboard,
    content,
    dirty,
    language,
    busy,
    errorKey,
    errorDetail,
    initialize,
    reset,
    reload,
    openFile,
    revealAndOpenFile,
    revealDirectory,
    closeFile,
    togglePin,
    saveFile,
    createEntry,
    moveEntry,
    copyNode,
    renameNode,
    pasteNode,
    deleteEntry,
    applyExternalChange,
    clearError,
  }
}

let sharedWorkspaceState: ReturnType<typeof createAgentWorkspaceState> | null = null

export function useAgentWorkspace() {
  sharedWorkspaceState ??= createAgentWorkspaceState()
  return sharedWorkspaceState
}
