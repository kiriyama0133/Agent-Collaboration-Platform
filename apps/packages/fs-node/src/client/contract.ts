/**
 * 文件系统端口。只描述"能力"，不描述"存在哪里"。
 *
 * 所有方法接受以 `/` 开头的虚拟绝对路径，实现负责把它映射到真实位置
 * （OPFS 里的子目录、主进程的工作区根目录……），调用方不需要知道。
 * 所有失败都归一成 `FileSystemError`，调用方只按 `code` 分支。
 */

export type FileEntryType = 'file' | 'directory'

export interface FileEntry {
  name: string
  type: FileEntryType
}

export interface FileSystem {
  /** 列出目录下的直接子项名字，不含 `.` / `..` */
  readdir(path: string): Promise<string[]>
  /**
   * 名字与类型一起返回。遍历目录的场景必须走这个：桌面端一次跨进程往返就够，
   * 而 `readdir` + 每个子项一次 `isDir` 是 N+1 次，几千个文件就是一堵 IPC 墙。
   */
  readdirEntries(path: string): Promise<FileEntry[]>
  isDir(path: string): Promise<boolean>
  exists(path: string): Promise<boolean>
  readText(path: string): Promise<string>
  writeText(path: string, content: string): Promise<void>
  /** 建单层目录，父目录必须已存在 */
  mkdir(path: string): Promise<void>
  rename(from: string, to: string): Promise<void>
  /** 删文件；对目录用 rmdir */
  unlink(path: string): Promise<void>
  /** 删空目录；非空目录由上层 `removeEntry` 递归清空 */
  rmdir(path: string): Promise<void>
}
