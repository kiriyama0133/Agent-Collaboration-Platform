/**
 * 工作区视图里不列出的目录/文件。
 *
 * 桌面端的项目根是用户自己选的真实目录，一旦选到带 `node_modules` 的工程，
 * 「把整个项目读成树」就意味着几万个节点：IPC 排队、VNode 一起建、Ark 的
 * TreeCollection 再来一遍，几百兆内存瞬间就没，页面直接卡死。
 * 树和工具列表是给人/模型看的视图，不是磁盘镜像，所以在这里就剪掉。
 *
 * 只影响「列出来」，不影响「访问」：`read_file('/node_modules/x/index.d.ts')`
 * 这类显式路径照样能读，端口层不做任何过滤。
 */
export const IGNORED_NAMES: ReadonlySet<string> = new Set([
  // 依赖
  'node_modules',
  'bower_components',
  'vendor',
  // 版本控制
  '.git',
  '.hg',
  '.svn',
  // 构建产物与缓存
  'dist',
  'build',
  'out',
  'obj',
  'target',
  '.next',
  '.nuxt',
  '.output',
  '.svelte-kit',
  '.turbo',
  '.cache',
  '.parcel-cache',
  '.vite',
  '.rollup.cache',
  // 测试与覆盖率
  'coverage',
  '.nyc_output',
  // 语言运行时
  '__pycache__',
  '.venv',
  'venv',
  '.pytest_cache',
  '.mypy_cache',
  '.gradle',
  // 编辑器/系统
  '.idea',
  '.vs',
  '.DS_Store',
  'Thumbs.db',
])

export function isIgnoredName(name: string): boolean {
  return IGNORED_NAMES.has(name)
}
