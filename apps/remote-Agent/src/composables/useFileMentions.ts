import { ref } from 'vue'
import { getFileSystem, readTree, type FileNode } from '@agent/fs-node/client'

export interface MentionFile {
  path: string
  name: string
  /** 名字之外的目录部分，列表里作为次要信息显示；根目录为 `/` */
  directory: string
}

const MATCH_LIMIT = 40

function flatten(nodes: FileNode[], directory: string, output: MentionFile[]): void {
  for (const node of nodes) {
    const target = `${directory === '/' ? '' : directory}/${node.name}`
    if (node.type === 'directory') flatten(node.children ?? [], target, output)
    else output.push({ path: node.path, name: node.name, directory })
  }
}

/**
 * 文件列表按需扫描：只在第一次按 `@` 时读一次树。
 * 树变了（新建、删除、agent 落盘）要调 `invalidate()`，否则补全里会出现已经删掉的文件。
 */
export function useFileMentions() {
  const files = ref<MentionFile[]>([])
  const loading = ref(false)
  let loaded = false
  let pending: Promise<void> | undefined

  async function load(): Promise<void> {
    loading.value = true
    try {
      const nodes = await readTree(await getFileSystem())
      const collected: MentionFile[] = []
      flatten(nodes, '/', collected)
      files.value = collected
      loaded = true
    } catch {
      // 没有激活项目或存储不可用时，补全就只能是空的：不让它把输入框搞崩
      files.value = []
    } finally {
      loading.value = false
    }
  }

  function ensure(): Promise<void> {
    if (loaded) return Promise.resolve()
    pending ??= load().finally(() => {
      pending = undefined
    })
    return pending
  }

  function invalidate(): void {
    loaded = false
  }

  return { files, loading, ensure, invalidate }
}

/** 子序列命中：`abts` 能匹配 `agentBridge.ts`，这是补全里最常用的一种输入方式 */
function subsequenceScore(name: string, query: string): number {
  let cursor = 0
  for (const char of query) {
    const hit = name.indexOf(char, cursor)
    if (hit < 0) return 0
    cursor = hit + 1
  }
  // 全部命中但跨得越远越不相关，压到子串命中之下
  return 200
}

function score(file: MentionFile, query: string): number {
  const name = file.name.toLowerCase()
  const path = file.path.toLowerCase()

  if (name === query) return 1000
  if (name.startsWith(query)) return 900
  if (name.includes(query)) return 800
  if (path.includes(query)) return 700
  return subsequenceScore(name, query)
}

export function matchMentions(files: MentionFile[], query: string, limit = MATCH_LIMIT): MentionFile[] {
  const needle = query.trim().toLowerCase()

  if (needle.length === 0) {
    return files.toSorted((left, right) => left.path.localeCompare(right.path)).slice(0, limit)
  }

  return files
    .map((file) => ({ file, value: score(file, needle) }))
    .filter((entry) => entry.value > 0)
    .toSorted((left, right) => {
      if (left.value !== right.value) return right.value - left.value
      return left.file.path.localeCompare(right.file.path)
    })
    .slice(0, limit)
    .map((entry) => entry.file)
}

export interface HighlightSegment {
  text: string
  hit: boolean
}

/** 只高亮连续命中的那段：补全列表的字号太小，逐字符打散反而更难读 */
export function splitHighlight(name: string, query: string): HighlightSegment[] {
  const needle = query.trim().toLowerCase()
  if (needle.length === 0) return [{ text: name, hit: false }]

  const index = name.toLowerCase().indexOf(needle)
  if (index < 0) return [{ text: name, hit: false }]

  const segments: HighlightSegment[] = []
  if (index > 0) segments.push({ text: name.slice(0, index), hit: false })
  segments.push({ text: name.slice(index, index + needle.length), hit: true })
  if (index + needle.length < name.length) segments.push({ text: name.slice(index + needle.length), hit: false })

  return segments
}
