export type SvgTokenKind = 'tag' | 'attr' | 'value' | 'punct' | 'comment' | 'text'

export interface SvgToken {
  kind: SvgTokenKind
  text: string
}

export interface SvgHighlightedLine {
  lineNumber: number
  tokens: SvgToken[]
}

export function formatSvgByteSize(markup: string): string {
  const trimmed = markup.trim()
  if (!trimmed) return '0 B'
  const bytes = new TextEncoder().encode(trimmed).byteLength
  if (bytes < 1024) return `${bytes} B`
  if (bytes < 1024 * 1024) return `${(bytes / 1024).toFixed(1)} KB`
  return `${(bytes / (1024 * 1024)).toFixed(1)} MB`
}

/**
 * 将紧凑或未缩进的 SVG XML 规范化为两空格缩进的多行结构，保留 <text> 内联文本不拆行。
 */
export function prettyFormatSvg(raw: string): string {
  const trimmed = raw.trim()
  if (!trimmed) return '<!-- Select or draw layers to inspect SVG -->'

  // 若本身已是带缩进的多行 SVG，仅做尾部空白清理
  if (trimmed.includes('\n  ')) {
    return trimmed
      .split(/\r?\n/)
      .map((line) => line.replace(/\s+$/, ''))
      .join('\n')
  }

  const separated = trimmed.replace(/>\s*</g, '>\n<')
  const rawLines = separated.split(/\r?\n/)
  const formatted: string[] = []
  let depth = 0

  for (const rawLine of rawLines) {
    const line = rawLine.trim()
    if (!line) continue

    const isClosingOnly = line.startsWith('</')
    const isCommentOrDecl = line.startsWith('<!') || line.startsWith('<?')
    const isSelfClosing = line.endsWith('/>')
    const hasInlineClose = /^<([A-Za-z_][\w:.-]*)(?:\s[^>]*)?>.*<\/\1>$/.test(line)

    if (isClosingOnly) {
      depth = Math.max(0, depth - 1)
    }

    formatted.push(`${'  '.repeat(depth)}${line}`)

    if (!isClosingOnly && !isCommentOrDecl && !isSelfClosing && !hasInlineClose && line.startsWith('<')) {
      depth += 1
    }
  }

  return formatted.join('\n')
}

function tokenizeTagFragment(tag: string, out: SvgToken[]) {
  // 处理注释或声明
  if (tag.startsWith('<!--') || tag.startsWith('<!') || tag.startsWith('<?')) {
    out.push({ kind: 'comment', text: tag })
    return
  }

  // 闭合标签 </g>
  if (tag.startsWith('</')) {
    out.push({ kind: 'tag', text: tag })
    return
  }

  // 起始标签头：<svg 或 <clipPath
  const headMatch = /^<\/?[A-Za-z_][\w:.-]*/.exec(tag)
  if (!headMatch) {
    out.push({ kind: 'text', text: tag })
    return
  }

  out.push({ kind: 'tag', text: headMatch[0] })
  let rest = tag.slice(headMatch[0].length)

  const attrPattern = /^(\s+)([A-Za-z_:][\w:.-]*)(=)("[^"]*"|'[^']*')/
  const boolAttrPattern = /^(\s+)([A-Za-z_:][\w:.-]*)(?=\s|\/?>)/

  while (rest.length > 0) {
    if (rest.startsWith('/>') || rest.startsWith('>')) {
      const closeLen = rest.startsWith('/>') ? 2 : 1
      out.push({ kind: 'tag', text: rest.slice(0, closeLen) })
      rest = rest.slice(closeLen)
      continue
    }

    const attrMatch = attrPattern.exec(rest)
    if (attrMatch) {
      out.push({ kind: 'text', text: attrMatch[1] })
      out.push({ kind: 'attr', text: attrMatch[2] })
      out.push({ kind: 'punct', text: attrMatch[3] })
      out.push({ kind: 'value', text: attrMatch[4] })
      rest = rest.slice(attrMatch[0].length)
      continue
    }

    const boolMatch = boolAttrPattern.exec(rest)
    if (boolMatch) {
      out.push({ kind: 'text', text: boolMatch[1] })
      out.push({ kind: 'attr', text: boolMatch[2] })
      rest = rest.slice(boolMatch[0].length)
      continue
    }

    const wsMatch = /^\s+/.exec(rest)
    if (wsMatch) {
      out.push({ kind: 'text', text: wsMatch[0] })
      rest = rest.slice(wsMatch[0].length)
      continue
    }

    // 兜底消费单字符，防止畸形片段死循环
    out.push({ kind: 'text', text: rest[0] })
    rest = rest.slice(1)
  }
}

function tokenizeLine(line: string): SvgToken[] {
  if (!line) return [{ kind: 'text', text: '' }]
  const tokens: SvgToken[] = []
  const tagRegex = /<!--[\s\S]*?-->|<[^>]+>/g
  let cursor = 0
  let match: RegExpExecArray | null

  while ((match = tagRegex.exec(line)) !== null) {
    if (match.index > cursor) {
      tokens.push({ kind: 'text', text: line.slice(cursor, match.index) })
    }
    tokenizeTagFragment(match[0], tokens)
    cursor = match.index + match[0].length
  }

  if (cursor < line.length) {
    tokens.push({ kind: 'text', text: line.slice(cursor) })
  }

  return tokens
}

export function tokenizeSvgLines(raw: string): SvgHighlightedLine[] {
  const formatted = prettyFormatSvg(raw)
  return formatted.split('\n').map((line, index) => ({
    lineNumber: index + 1,
    tokens: tokenizeLine(line),
  }))
}
