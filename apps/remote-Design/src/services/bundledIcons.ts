import {
  icons as guidanceIcons,
  info as guidanceInfo,
  metadata as guidanceMetadata,
} from '@iconify-json/guidance'
import type { Editor } from '@open-pencil/core'
import {
  createIconifyProvider,
  createIconProvider,
  parseIconName,
  placeIcon,
  recolorIcon,
  swapIcon,
  type IconCollection,
  type IconData,
  type IconProvider,
  type IconSearchResult,
} from '@open-pencil/core/icons'
import type {
  BundledIconSetSummary,
  DesignMutationOptions,
  DesignNodeReceipt,
  InsertIconInput,
  InsertIconsBatchResult,
  SearchIconsOptions,
  SearchIconsQueryHit,
  SearchIconsResult,
} from '../types/canvas'
import { resolveColorInput } from './designTokens'
import {
  formatReceiptsByMode,
  readNodeReceipt,
  runCanvasTransaction,
} from './openpencilMutations'

type IconifyClientAdapter = NonNullable<Parameters<typeof createIconifyProvider>[0]>
type IconifyClientIconSet = Awaited<ReturnType<IconifyClientAdapter['fetchCollection']>>

export const BUNDLED_GUIDANCE_PREFIX = 'guidance'

const guidanceCategoriesMap: Record<string, string[]> = guidanceMetadata.categories ?? {}
const guidanceCategoryNames = Object.keys(guidanceCategoriesMap)
const guidanceRawIconNames = Object.keys(guidanceIcons.icons)
const guidanceFullIconNames = guidanceRawIconNames.map(
  (name) => `${BUNDLED_GUIDANCE_PREFIX}:${name}`
)

const iconToCategories = new Map<string, string[]>()
for (const [category, names] of Object.entries(guidanceCategoriesMap)) {
  for (const iconName of names) {
    const existing = iconToCategories.get(iconName)
    if (existing) {
      existing.push(category)
    } else {
      iconToCategories.set(iconName, [category])
    }
  }
}

export const BUNDLED_ICON_SETS: BundledIconSetSummary[] = [
  {
    prefix: BUNDLED_GUIDANCE_PREFIX,
    name: guidanceInfo.name || 'Guidance',
    total: guidanceRawIconNames.length,
    offline: true,
    categories: guidanceCategoryNames,
  },
]

function rankBundledGuidanceIcons(
  query: string,
  limit = 16,
  categoryFilter?: string
): IconSearchResult {
  const normalizedCategory = categoryFilter?.trim().toLowerCase()
  const pool = normalizedCategory
    ? guidanceRawIconNames.filter((name) =>
        (iconToCategories.get(name) ?? []).some(
          (cat) => cat.toLowerCase() === normalizedCategory || cat.toLowerCase().includes(normalizedCategory)
        )
      )
    : guidanceRawIconNames

  const cleanQuery = query
    .trim()
    .toLowerCase()
    .replace(/^guidance:/, '')

  if (!cleanQuery || cleanQuery === '*') {
    const sliced = pool.slice(0, limit).map((name) => `${BUNDLED_GUIDANCE_PREFIX}:${name}`)
    return {
      icons: sliced,
      total: pool.length,
      collections: {
        [BUNDLED_GUIDANCE_PREFIX]: {
          name: guidanceInfo.name || 'Guidance',
          total: pool.length,
          category: guidanceInfo.category ?? 'UI 24px',
        },
      },
    }
  }

  const tokens = cleanQuery.split(/[\s:_-]+/).filter(Boolean)
  const scored: Array<{ name: string; score: number }> = []

  for (const name of pool) {
    const lowerName = name.toLowerCase()
    const cats = (iconToCategories.get(name) ?? []).map((c) => c.toLowerCase())
    let score = 0

    if (lowerName === cleanQuery) {
      score += 120
    } else if (lowerName.startsWith(cleanQuery)) {
      score += 90
    } else if (lowerName.includes(cleanQuery)) {
      score += 70
    }

    let matchedTokens = 0
    for (const token of tokens) {
      const nameParts = lowerName.split('-')
      if (nameParts.includes(token)) {
        score += 35
        matchedTokens += 1
      } else if (lowerName.includes(token)) {
        score += 20
        matchedTokens += 1
      } else if (cats.some((cat) => cat === token || cat.includes(token))) {
        score += 14
        matchedTokens += 1
      }
    }

    if (tokens.length > 1 && matchedTokens === tokens.length) {
      score += 30
    }

    if (score > 0) {
      // 同分时短名称优先（通常更通用，如 "bell" 优先于 "alarm-bell-off"）
      scored.push({ name, score: score - Math.min(10, name.length * 0.2) })
    }
  }

  const sorted = scored.toSorted((a, b) => b.score - a.score)
  const icons = sorted
    .slice(0, limit)
    .map((item) => `${BUNDLED_GUIDANCE_PREFIX}:${item.name}`)

  return {
    icons,
    total: sorted.length,
    collections:
      sorted.length > 0
        ? {
            [BUNDLED_GUIDANCE_PREFIX]: {
              name: guidanceInfo.name || 'Guidance',
              total: sorted.length,
              category: guidanceInfo.category ?? 'UI 24px',
            },
          }
        : {},
  }
}

function createBundledGuidanceProvider(): IconProvider {
  const collectionMeta: IconCollection = {
    prefix: BUNDLED_GUIDANCE_PREFIX,
    name: guidanceInfo.name || 'Guidance',
    total: guidanceRawIconNames.length,
    category: guidanceInfo.category ?? 'UI 24px',
    license: guidanceInfo.license?.title ?? 'CC BY 4.0',
    multicolor: false,
  }

  const localClient: IconifyClientAdapter = {
    async fetchCollection(prefix) {
      if (prefix !== BUNDLED_GUIDANCE_PREFIX) {
        throw new Error(`Bundled icon set "${prefix}" is not installed locally`)
      }
      return guidanceIcons as unknown as IconifyClientIconSet
    },
    async collections() {
      return [collectionMeta]
    },
    async collectionIcons(prefix) {
      return prefix === BUNDLED_GUIDANCE_PREFIX ? guidanceFullIconNames : []
    },
    async search(query, options) {
      if (options?.prefix && options.prefix !== BUNDLED_GUIDANCE_PREFIX) {
        return { icons: [], total: 0, collections: {} }
      }
      return rankBundledGuidanceIcons(query, options?.limit ?? 16)
    },
  }

  return createIconifyProvider(localClient)
}

export const bundledGuidanceProvider: IconProvider = createBundledGuidanceProvider()

/**
 * 构建 OpenPencil 统一图标源：
 * - `guidance:*` 100% 走本地离线打包的 `@iconify-json/guidance`（零网络延迟、离线可用）；
 * - 其余前缀（如 `lucide:*`、`tabler:*`、`mdi:*`、`solar:*`、`material-symbols-outlined:*`）自动回退至 OpenPencil 内置 Iconify / Google Fonts 提供器。
 */
export function createOpenPencilIconProvider(): IconProvider {
  const composite = createIconProvider(undefined, [
    {
      prefixes: [BUNDLED_GUIDANCE_PREFIX],
      provider: bundledGuidanceProvider,
    },
  ])

  return {
    ...composite,
    async search(query, options = {}) {
      const limit = options.limit ?? 16
      if (options.prefix === BUNDLED_GUIDANCE_PREFIX) {
        return rankBundledGuidanceIcons(query, limit)
      }
      const res = await composite.search(query, { ...options, limit })
      const deduped = Array.from(new Set(res.icons)).slice(0, limit)
      return {
        ...res,
        icons: deduped,
        total: Math.max(res.total, deduped.length),
      }
    },
  }
}

export function normalizeIconIdentifier(raw: string): string {
  const clean = raw.trim()
  if (!clean) return clean
  if (parseIconName(clean)) return clean
  if (clean in guidanceIcons.icons) {
    return `${BUNDLED_GUIDANCE_PREFIX}:${clean}`
  }
  return `${BUNDLED_GUIDANCE_PREFIX}:${clean}`
}

export async function searchOpenPencilIcons(
  editor: Editor,
  options: SearchIconsOptions = {}
): Promise<SearchIconsResult> {
  const limit = Math.min(100, Math.max(1, Math.round(options.limit ?? 16)))
  const rawQueries =
    options.queries && options.queries.length > 0 ? options.queries : ['*']
  const prefix = options.prefix?.trim() || undefined
  const category = options.category?.trim() || undefined
  const forceOffline =
    options.offlineOnly === true ||
    prefix === BUNDLED_GUIDANCE_PREFIX ||
    Boolean(category)

  const results: Record<string, SearchIconsQueryHit> = {}
  let fellBackToOffline = false

  await Promise.all(
    rawQueries.map(async (rawQuery) => {
      const key = rawQuery.trim() || '*'
      if (forceOffline) {
        const hit = rankBundledGuidanceIcons(key, limit, category)
        results[key] = { icons: hit.icons, total: hit.total }
        return
      }

      if (key === '*') {
        const hit = rankBundledGuidanceIcons('*', limit)
        results[key] = { icons: hit.icons, total: hit.total }
        return
      }

      try {
        const hit = await editor.iconProvider.search(key, { limit, prefix })
        // 若未限定其他 prefix，确保内置离线 guidance 的高匹配项排在前面且立即可用
        if (!prefix) {
          const localHit = rankBundledGuidanceIcons(key, Math.min(8, limit))
          const merged = Array.from(new Set([...localHit.icons, ...hit.icons])).slice(0, limit)
          results[key] = {
            icons: merged,
            total: Math.max(hit.total, merged.length),
          }
        } else {
          results[key] = { icons: hit.icons, total: hit.total }
        }
      } catch {
        fellBackToOffline = true
        const hit = rankBundledGuidanceIcons(key, limit, category)
        results[key] = { icons: hit.icons, total: hit.total }
      }
    })
  )

  return {
    bundledSets: BUNDLED_ICON_SETS,
    ...(fellBackToOffline
      ? {
          note: '在线 Iconify 检索不可用，已自动回退至本地内置离线图标集 guidance（360 个 24px 矢量图标）。',
        }
      : {}),
    results,
  }
}

export async function insertOpenPencilIcons(
  editor: Editor,
  items: InsertIconInput[],
  options: DesignMutationOptions,
  onCommit: () => void
): Promise<InsertIconsBatchResult> {
  const dryRun = options.dryRun === true
  const responseMode = options.responseMode ?? 'summary'

  // 1. 先按尺寸分组预加载所有请求的矢量图标数据（内置 guidance 0ms 内存直出，在线图标集自动合并 HTTP 请求）
  const namesBySize = new Map<number, Set<string>>()
  const normalizedItems = items.map((item) => {
    const normalizedIcon = normalizeIconIdentifier(item.icon)
    const size = Math.max(4, Math.round(item.size ?? 24))
    let set = namesBySize.get(size)
    if (!set) {
      set = new Set()
      namesBySize.set(size, set)
    }
    set.add(normalizedIcon)
    return {
      ...item,
      normalizedIcon,
      resolvedSize: size,
    }
  })

  const loadedByKey = new Map<string, IconData>()
  await Promise.all(
    Array.from(namesBySize.entries()).map(async ([size, nameSet]) => {
      const names = Array.from(nameSet)
      const fetched = await editor.iconProvider.icons(names, size)
      for (const [iconName, iconData] of fetched.entries()) {
        if (iconData.paths.length > 0) {
          loadedByKey.set(`${iconName}@${size}`, iconData)
        }
      }
    })
  )

  // 2. 在原子画布事务中一次性落盘所有图标 Frame 与着色（支持 dryRun 预演回滚）
  return runCanvasTransaction(editor, dryRun, onCommit, () => {
    const pageId = editor.state.currentPageId
    const idMap: Record<string, string> = {}
    const notFound: string[] = []
    const allWarnings: string[] = []
    const touched: Array<{
      id: string
      tempId?: string
      action: 'created' | 'updated'
      warnings: string[]
    }> = []
    let insertedCount = 0
    let updatedCount = 0

    for (const item of normalizedItems) {
      const iconData = loadedByKey.get(`${item.normalizedIcon}@${item.resolvedSize}`)
      if (!iconData) {
        notFound.push(item.normalizedIcon)
        allWarnings.push(
          `icon_not_found: 未找到图标 "${item.normalizedIcon}"，请调用 pencil_search_icons 检索可用图标名（推荐内置离线集 guidance:*）。`
        )
        continue
      }

      const colorRgba = resolveColorInput(item.color ?? '$foreground') ?? {
        r: 0.11,
        g: 0.1,
        b: 0.13,
        a: 1,
      }
      const itemWarnings: string[] = []

      if (item.replaceNodeId) {
        const existing = editor.getNode(item.replaceNodeId)
        if (!existing) {
          throw new Error(`node_not_found: 待替换的图标节点 "${item.replaceNodeId}" 不存在。`)
        }
        if (item.size !== undefined) {
          editor.updateNode(existing.id, {
            width: item.resolvedSize,
            height: item.resolvedSize,
          })
        }
        swapIcon(editor.graph, existing.id, iconData)
        recolorIcon(editor.graph, existing.id, colorRgba)

        const extraUpdates: Record<string, unknown> = {}
        if (item.name?.trim()) extraUpdates.name = item.name.trim()
        if (item.x !== undefined) extraUpdates.x = item.x
        if (item.y !== undefined) extraUpdates.y = item.y
        if (item.layoutAlignSelf !== undefined) extraUpdates.layoutAlignSelf = item.layoutAlignSelf
        if (Object.keys(extraUpdates).length > 0) {
          editor.updateNode(existing.id, extraUpdates)
        }

        if (item.tempId) idMap[item.tempId] = existing.id
        updatedCount += 1
        touched.push({
          id: existing.id,
          tempId: item.tempId,
          action: 'updated',
          warnings: itemWarnings,
        })
        continue
      }

      const targetParentId = item.parentId ? item.parentId : pageId
      if (targetParentId !== pageId && !editor.getNode(targetParentId)) {
        throw new Error(`parent_not_found: 目标父容器 "${targetParentId}" 不存在。`)
      }

      const overrides: Record<string, unknown> = {
        x: Math.round(item.x ?? 0),
        y: Math.round(item.y ?? 0),
      }
      if (item.name?.trim()) {
        overrides.name = item.name.trim()
      }
      if (item.layoutAlignSelf !== undefined) {
        overrides.layoutAlignSelf = item.layoutAlignSelf
      }

      const placedFrame = placeIcon(editor.graph, targetParentId, iconData, {
        size: item.resolvedSize,
        color: colorRgba,
        overrides,
      })

      if (item.index !== undefined) {
        const parentRef = editor.graph.getNode(targetParentId)
        if (parentRef) {
          const filtered = parentRef.childIds.filter((cid) => cid !== placedFrame.id)
          const clamped = Math.max(0, Math.min(filtered.length, Math.floor(item.index)))
          filtered.splice(clamped, 0, placedFrame.id)
          parentRef.childIds = filtered
        }
      }

      if (item.tempId) {
        idMap[item.tempId] = placedFrame.id
      }
      insertedCount += 1
      touched.push({
        id: placedFrame.id,
        tempId: item.tempId,
        action: 'created',
        warnings: itemWarnings,
      })
    }

    editor.layOutStaleCurrentPage()
    const receipts: DesignNodeReceipt[] = []
    for (const entry of touched) {
      const receipt = readNodeReceipt(editor, entry.id, {
        action: entry.action,
        tempId: entry.tempId,
        warnings: entry.warnings,
      })
      if (receipt) receipts.push(receipt)
    }

    return {
      dryRun,
      insertedCount,
      updatedCount,
      notFound,
      ...(Object.keys(idMap).length > 0 ? { idMap } : {}),
      warnings: allWarnings,
      nodes: formatReceiptsByMode(receipts, responseMode),
    }
  })
}
