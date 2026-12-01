/**
 * vue-diff-next 只认它自己那套语言名（`cs` 不是 `csharp`，`bash` 不是 `shell`），
 * 和 Monaco 的 id 不是一套，所以这里单独维护一份。未知扩展名一律退回纯文本。
 */
const LANGUAGE_BY_EXTENSION: Record<string, string> = {
  ts: 'ts',
  mts: 'ts',
  cts: 'ts',
  tsx: 'tsx',
  js: 'js',
  mjs: 'js',
  cjs: 'js',
  jsx: 'jsx',
  vue: 'vue',
  json: 'json',
  html: 'html',
  htm: 'html',
  css: 'css',
  scss: 'scss',
  sass: 'scss',
  less: 'scss',
  md: 'md',
  markdown: 'md',
  yml: 'yaml',
  yaml: 'yaml',
  toml: 'toml',
  ini: 'ini',
  conf: 'ini',
  cfg: 'ini',
  xml: 'xml',
  svg: 'xml',
  sql: 'sql',
  csv: 'csv',
  py: 'py',
  rb: 'plain',
  go: 'go',
  rs: 'rs',
  java: 'java',
  kt: 'plain',
  cs: 'cs',
  c: 'c',
  h: 'c',
  cpp: 'cpp',
  cc: 'cpp',
  hpp: 'cpp',
  php: 'php',
  lua: 'lua',
  pl: 'pl',
  sh: 'bash',
  bash: 'bash',
  zsh: 'bash',
  ps1: 'pwsh',
  dockerfile: 'docker',
  makefile: 'make',
}

const LANGUAGE_BY_NAME: Record<string, string> = {
  dockerfile: 'docker',
  makefile: 'make',
}

export function diffLanguageOf(path?: string): string {
  if (!path) return 'plain'

  const name = path.slice(path.lastIndexOf('/') + 1).toLowerCase()
  const byName = LANGUAGE_BY_NAME[name]
  if (byName) return byName

  const dot = name.lastIndexOf('.')
  if (dot <= 0) return 'plain'

  return LANGUAGE_BY_EXTENSION[name.slice(dot + 1)] ?? 'plain'
}
