import { diffLines } from 'diff'

export interface LineChangeStat {
  added: number
  removed: number
}

/** 给折叠标题用的「+12 −3」。按行算，跟 diff 视图里看到的行数一致。 */
export function countLineChanges(before: string, after: string): LineChangeStat {
  let added = 0
  let removed = 0

  for (const part of diffLines(before, after)) {
    if (part.added) added += part.count ?? 0
    else if (part.removed) removed += part.count ?? 0
  }

  return { added, removed }
}
