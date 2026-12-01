import type { FileSystem } from '../contract'
import { joinPath } from '../paths'
import { createZip, type ZipEntry } from './zip'

export interface WorkspaceArchive {
  blob: Blob
  fileName: string
  fileCount: number
  directoryCount: number
}

interface Collected {
  entries: ZipEntry[]
  files: number
  directories: number
}

const encoder = new TextEncoder()

/**
 * 把当前项目的整个文件根打成 zip。
 *
 * 只走 `readText`：端口本身只有文本能力，工作区里的东西按约定都是文本，
 * 二进制资源不在这一层（真需要时是给端口加二进制方法，而不是在这里猜编码）。
 * 目录条目显式写进包里，否则空文件夹会在解压后消失。
 */
export async function exportWorkspace(fs: FileSystem, projectName: string): Promise<WorkspaceArchive> {
  const folder = safeName(projectName, 'workspace')
  const collected = await walk(fs, '/', `${folder}/`)

  return {
    blob: await createZip(collected.entries),
    fileName: `${folder}-${stamp(new Date())}.zip`,
    fileCount: collected.files,
    directoryCount: collected.directories,
  }
}

/**
 * 兄弟节点并发读，合并时再按名字顺序拼回去：
 * 逐个 await 在几十个文件上会把导出拖成串行 RTT，而顺序又必须稳定。
 */
async function walk(fs: FileSystem, dir: string, prefix: string): Promise<Collected> {
  const names = (await fs.readdir(dir)).toSorted((left, right) =>
    left.localeCompare(right, 'zh-Hans-CN', { numeric: true })
  )

  const parts = await Promise.all(
    names.map(async (name): Promise<Collected> => {
      const path = joinPath(dir, name)
      const target = `${prefix}${name}/`

      if (!(await fs.isDir(path))) {
        const text = await fs.readText(path)
        return { entries: [{ path: `${prefix}${name}`, data: encoder.encode(text) }], files: 1, directories: 0 }
      }

      const inner = await walk(fs, path, target)
      return {
        entries: [{ path: target }, ...inner.entries],
        files: inner.files,
        directories: inner.directories + 1,
      }
    })
  )

  return {
    entries: parts.flatMap((part) => part.entries),
    files: parts.reduce((sum, part) => sum + part.files, 0),
    directories: parts.reduce((sum, part) => sum + part.directories, 0),
  }
}

/** 项目名会同时进文件名和 zip 内目录名：斜杠会多切一层目录，冒号星号在 Windows 上不能做文件名 */
function safeName(name: string, fallback: string): string {
  const cleaned = name
    .trim()
    // eslint-disable-next-line no-control-regex -- 控制字符会让解压工具直接把包判成损坏
    .replace(/[\\/:*?"<>|\u0000-\u001f]+/g, '-')
    .replace(/\s+/g, ' ')
    .replace(/^\.+/, '')
    .slice(0, 60)
    .trim()

  return cleaned.length > 0 ? cleaned : fallback
}

const pad2 = (value: number) => String(value).padStart(2, '0')

function stamp(date: Date): string {
  return `${date.getFullYear()}${pad2(date.getMonth() + 1)}${pad2(date.getDate())}`
}
