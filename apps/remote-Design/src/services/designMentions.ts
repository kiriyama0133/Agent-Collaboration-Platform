import { listStyleGuideKeys } from './designStyleGuides'

export interface MentionedLayerRef {
  id: string
  name: string
  type: string
  width: number
  height: number
  isComponent?: boolean
  fillHex?: string
  textPreview?: string
}

export interface CanvasLayerCandidate extends MentionedLayerRef {
  depth: number
  selected: boolean
}

export interface PaletteSwatchItem {
  hex: string
  token?: string
}

export interface StylePresetOption {
  key: string
  actionLabel: string
  description: string
  featured?: boolean
}

const PRESET_METADATA: Record<string, Omit<StylePresetOption, 'key'>> = {
  'editorial-showcase': {
    actionLabel: '使用此方案 →',
    description: '品牌展示卡片与视觉海报',
    featured: true,
  },
  'saas-clean': {
    actionLabel: '后台组件风',
    description: '现代极简 SaaS 表单与卡片',
  },
  'dense-workbench': {
    actionLabel: '高密工作台',
    description: 'IDE 检查器与专业工具面板',
  },
  'wireframe-sketch': {
    actionLabel: '线框草图风',
    description: '低保真信息架构与流程原型',
  },
}

const DISPLAY_ORDER = ['editorial-showcase', 'saas-clean', 'dense-workbench', 'wireframe-sketch']

export function getInteractiveStylePresets(): StylePresetOption[] {
  const available = new Set(listStyleGuideKeys())
  return DISPLAY_ORDER.filter((key) => available.has(key)).map((key) => {
    const meta = PRESET_METADATA[key]
    return {
      key,
      actionLabel: meta.actionLabel,
      description: meta.description,
      featured: meta.featured,
    }
  })
}

export function isComponentNodeType(type: string): boolean {
  return type === 'COMPONENT' || type === 'COMPONENT_SET' || type === 'INSTANCE'
}

export function formatLayerTypeShort(type: string): string {
  switch (type) {
    case 'COMPONENT':
    case 'COMPONENT_SET':
      return 'Component'
    case 'INSTANCE':
      return 'Instance'
    case 'FRAME':
      return 'Frame'
    case 'SECTION':
      return 'Section'
    case 'GROUP':
      return 'Group'
    case 'TEXT':
      return 'Text'
    case 'ELLIPSE':
      return 'Ellipse'
    case 'VECTOR':
    case 'STAR':
    case 'POLYGON':
      return 'Vector'
    default:
      return 'Rect'
  }
}

const CANVAS_CONTEXT_MARKER = '\n\n[当前 OpenPencil 画布：'
const MENTIONS_TAG_REGEX = /<layer_mentions>([\s\S]*?)<\/layer_mentions>/

export function formatMentionsContextBlock(mentions: MentionedLayerRef[]): string {
  if (mentions.length === 0) return ''
  const serialized = JSON.stringify(
    mentions.map((item) => ({
      id: item.id,
      name: item.name,
      type: item.type,
      width: item.width,
      height: item.height,
      isComponent: item.isComponent,
    }))
  )
  const lines = mentions.map((item) => {
    const extras: string[] = [`type=${item.type}`, `size=${item.width}×${item.height}`]
    if (item.fillHex) extras.push(`fill=${item.fillHex}`)
    if (item.textPreview) extras.push(`text="${item.textPreview.slice(0, 40)}"`)
    return `- @${item.name} (nodeId: "${item.id}", ${extras.join(', ')})`
  })
  return `\n<layer_mentions>${serialized}</layer_mentions>\n[用户显式 @ 引用的目标图层/组件（请优先针对以下 nodeId 读取或修改）]\n${lines.join('\n')}`
}

export function parseStoredUserMessage(rawText: string): {
  content: string
  mentions: MentionedLayerRef[]
} {
  let mentions: MentionedLayerRef[] = []
  const tagMatch = MENTIONS_TAG_REGEX.exec(rawText)
  if (tagMatch?.[1]) {
    try {
      const parsed = JSON.parse(tagMatch[1]) as unknown
      if (Array.isArray(parsed)) {
        mentions = parsed.filter(
          (item): item is MentionedLayerRef =>
            Boolean(item) &&
            typeof item === 'object' &&
            typeof (item as MentionedLayerRef).id === 'string' &&
            typeof (item as MentionedLayerRef).name === 'string'
        )
      }
    } catch {
      mentions = []
    }
  }

  const markerIdx = rawText.indexOf(CANVAS_CONTEXT_MARKER)
  const cleanText = markerIdx >= 0 ? rawText.slice(0, markerIdx) : rawText.replace(MENTIONS_TAG_REGEX, '')
  return {
    content: cleanText.trim(),
    mentions,
  }
}

export interface AssistantStructuredInsights {
  hexColors: string[]
  presets: StylePresetOption[]
  referencedLayers: MentionedLayerRef[]
}

const HEX_COLOR_REGEX = /#[0-9A-Fa-f]{6}\b/g

export function extractAssistantStructuredInsights(
  content: string,
  canvasLayers: MentionedLayerRef[]
): AssistantStructuredInsights {
  if (!content.trim()) {
    return { hexColors: [], presets: [], referencedLayers: [] }
  }

  const uniqueHex = new Set<string>()
  let match: RegExpExecArray | null
  HEX_COLOR_REGEX.lastIndex = 0
  while ((match = HEX_COLOR_REGEX.exec(content)) !== null) {
    uniqueHex.add(match[0].toUpperCase())
    if (uniqueHex.size >= 6) break
  }
  // 至少出现 2 个色值时才渲染结构化色板卡，避免把普通单色提及误当成色板推荐
  const hexColors = uniqueHex.size >= 2 ? Array.from(uniqueHex) : []

  const lower = content.toLowerCase()
  const presets = getInteractiveStylePresets().filter((preset) => lower.includes(preset.key))

  const referencedLayers: MentionedLayerRef[] = []
  const seenNames = new Set<string>()
  for (const layer of canvasLayers) {
    const cleanName = layer.name.trim()
    if (cleanName.length < 2 || seenNames.has(cleanName)) continue
    if (content.includes(cleanName)) {
      seenNames.add(cleanName)
      referencedLayers.push(layer)
      if (referencedLayers.length >= 4) break
    }
  }

  return { hexColors, presets, referencedLayers }
}
