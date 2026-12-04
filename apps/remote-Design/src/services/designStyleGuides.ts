/**
 * 按需动态加载 OpenPencil 设计风格规范（单次会话内去重缓存）。
 * 风格 Markdown 片段统一存放在 `tools/openpencil-plugin/skills/openpencil-design/styles/*.md`，
 * 运行时由 Vite glob 自动发现，不在此处硬编码风格正文。
 */
const rawModules = import.meta.glob(
  '../../../../tools/openpencil-plugin/skills/openpencil-design/styles/*.md',
  {
    query: '?raw',
    import: 'default',
    eager: true,
  }
) as Record<string, string>

const styleRegistry = new Map<string, string>()

for (const [path, content] of Object.entries(rawModules)) {
  const filename = path.split('/').pop() ?? ''
  const key = filename.replace(/\.md$/i, '')
  if (key) {
    styleRegistry.set(key, content.trim())
  }
}

let activeSessionKey = 'default'
const loadedBySession = new Map<string, Set<string>>()

export function setStyleGuideSession(sessionKey: string): void {
  activeSessionKey = sessionKey || 'default'
}

export function resetStyleGuideSession(sessionKey?: string): void {
  const target = sessionKey ?? activeSessionKey
  loadedBySession.delete(target)
}

export function listStyleGuideKeys(): string[] {
  return Array.from(styleRegistry.keys()).toSorted()
}

export interface StyleGuideResult {
  styleKey: string
  cached: boolean
  availableKeys: string[]
  content: string
}

export function getDesignStyleGuide(styleKey: string, forceReload = false): StyleGuideResult {
  const normalized = styleKey.trim().toLowerCase()
  const availableKeys = listStyleGuideKeys()
  const content = styleRegistry.get(normalized)

  if (!content) {
    throw new Error(
      `未知设计风格 "${styleKey}"。可选 styleKey：${availableKeys.join(', ')}`
    )
  }

  let seen = loadedBySession.get(activeSessionKey)
  if (!seen) {
    seen = new Set<string>()
    loadedBySession.set(activeSessionKey, seen)
  }

  if (!forceReload && seen.has(normalized)) {
    return {
      styleKey: normalized,
      cached: true,
      availableKeys,
      content: `Style guide "${normalized}" was already loaded in this session. Reuse the guidelines above without re-fetching (pass forceReload: true only if needed).`,
    }
  }

  seen.add(normalized)
  return {
    styleKey: normalized,
    cached: false,
    availableKeys,
    content,
  }
}
