import denseWorkbench from './skills/openpencil-design/styles/dense-workbench.md?raw'
import editorialShowcase from './skills/openpencil-design/styles/editorial-showcase.md?raw'
import polishAntipatterns from './skills/openpencil-design/styles/polish-antipatterns.md?raw'
import saasClean from './skills/openpencil-design/styles/saas-clean.md?raw'
import wireframeSketch from './skills/openpencil-design/styles/wireframe-sketch.md?raw'

const STYLE_GUIDES: Record<string, string> = {
  'saas-clean': saasClean.trim(),
  'dense-workbench': denseWorkbench.trim(),
  'editorial-showcase': editorialShowcase.trim(),
  'wireframe-sketch': wireframeSketch.trim(),
  'polish-antipatterns': polishAntipatterns.trim(),
}

const STYLE_SESSION_KEY = Symbol.for('@agent/openpencil/style-session')
const loadedBySession = new Map<string, Set<string>>()

function currentSessionKey(): string {
  const val = (globalThis as Record<PropertyKey, unknown>)[STYLE_SESSION_KEY]
  return typeof val === 'string' && val.length > 0 ? val : 'default'
}

export interface PluginStyleGuideResult {
  styleKey: string
  cached: boolean
  availableKeys: string[]
  content: string
}

export function listPluginStyleGuideKeys(): string[] {
  return Object.keys(STYLE_GUIDES).toSorted()
}

export function getPluginStyleGuide(styleKey: string, forceReload = false): PluginStyleGuideResult {
  const normalized = styleKey.trim().toLowerCase()
  const availableKeys = listPluginStyleGuideKeys()
  const content = STYLE_GUIDES[normalized]

  if (!content) {
    throw new Error(`未知设计风格 "${styleKey}"。可选 styleKey：${availableKeys.join(', ')}`)
  }

  const sessionKey = currentSessionKey()
  let seen = loadedBySession.get(sessionKey)
  if (!seen) {
    seen = new Set<string>()
    loadedBySession.set(sessionKey, seen)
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
