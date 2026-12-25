<script setup lang="ts">
import { onBeforeUnmount, onMounted, ref, watch } from 'vue'
import * as monaco from 'monaco-editor/editor/editor.api'
import 'monaco-editor/editor/browser/coreCommands'
import 'monaco-editor/editor/contrib/bracketMatching/browser/bracketMatching'
import 'monaco-editor/editor/contrib/clipboard/browser/clipboard'
import 'monaco-editor/editor/contrib/comment/browser/comment'
import 'monaco-editor/editor/contrib/find/browser/findController'
import 'monaco-editor/editor/contrib/folding/browser/folding'
import editorWorker from 'monaco-editor/editor/editor.worker?worker'
import jsonWorker from 'monaco-editor/language/json/json.worker?worker'
import cssWorker from 'monaco-editor/language/css/css.worker?worker'
import htmlWorker from 'monaco-editor/language/html/html.worker?worker'
import tsWorker from 'monaco-editor/language/typescript/ts.worker?worker'

/**
 * 仅按需动态加载实际打开文件的语言语法与服务，避免全量引入 80+ 门无用语言包。
 */
const LANGUAGE_LOADERS: Record<string, () => Promise<unknown>> = {
  typescript: () =>
    Promise.all([
      import('monaco-editor/languages/definitions/typescript/register'),
      import('monaco-editor/language/typescript/monaco.contribution'),
    ]),
  javascript: () =>
    Promise.all([
      import('monaco-editor/languages/definitions/javascript/register'),
      import('monaco-editor/language/typescript/monaco.contribution'),
    ]),
  json: () => import('monaco-editor/language/json/monaco.contribution'),
  css: () =>
    Promise.all([
      import('monaco-editor/languages/definitions/css/register'),
      import('monaco-editor/language/css/monaco.contribution'),
    ]),
  scss: () =>
    Promise.all([
      import('monaco-editor/languages/definitions/scss/register'),
      import('monaco-editor/language/css/monaco.contribution'),
    ]),
  less: () =>
    Promise.all([
      import('monaco-editor/languages/definitions/less/register'),
      import('monaco-editor/language/css/monaco.contribution'),
    ]),
  html: () =>
    Promise.all([
      import('monaco-editor/languages/definitions/html/register'),
      import('monaco-editor/language/html/monaco.contribution'),
    ]),
  markdown: () => import('monaco-editor/languages/definitions/markdown/register'),
  csharp: () => import('monaco-editor/languages/definitions/csharp/register'),
  python: () => import('monaco-editor/languages/definitions/python/register'),
  go: () => import('monaco-editor/languages/definitions/go/register'),
  rust: () => import('monaco-editor/languages/definitions/rust/register'),
  java: () => import('monaco-editor/languages/definitions/java/register'),
  sql: () => import('monaco-editor/languages/definitions/sql/register'),
  yaml: () => import('monaco-editor/languages/definitions/yaml/register'),
  shell: () => import('monaco-editor/languages/definitions/shell/register'),
  xml: () => import('monaco-editor/languages/definitions/xml/register'),
  ini: () => import('monaco-editor/languages/definitions/ini/register'),
}

const loadedLanguages = new Set<string>(['plaintext'])

async function ensureLanguageLoaded(language: string): Promise<void> {
  if (loadedLanguages.has(language)) return
  const loader = LANGUAGE_LOADERS[language]
  if (!loader) return
  try {
    await loader()
    loadedLanguages.add(language)
  } catch {
    // 加载失败时退回 plaintext，不影响编辑
  }
}

type MonacoEnvironmentLike = {
  getWorker: (workerId: string, label: string) => Worker
}

const monacoHostGlobal = globalThis as { MonacoEnvironment?: MonacoEnvironmentLike }
if (!monacoHostGlobal.MonacoEnvironment) {
  monacoHostGlobal.MonacoEnvironment = {
    getWorker(_workerId, label) {
      if (label === 'json') return new jsonWorker()
      if (label === 'css' || label === 'scss' || label === 'less') return new cssWorker()
      if (label === 'html' || label === 'handlebars' || label === 'razor') return new htmlWorker()
      if (label === 'typescript' || label === 'javascript') return new tsWorker()
      return new editorWorker()
    },
  }
}

const LARGE_FILE_THRESHOLD_CHARS = 300_000
const MAX_CACHED_MODELS = 12

const props = defineProps<{
  path: string
  openPaths: string[]
  modelValue: string
  language: string
  theme: 'light' | 'dark'
  revealRequest?: { path: string; line: number; seq: number } | null
}>()

const emit = defineEmits<{
  'update:modelValue': [value: string]
  save: []
}>()

const host = ref<HTMLDivElement>()
let editor: monaco.editor.IStandaloneCodeEditor | null = null
let suppressingChange = false

// 单实例复用编辑器 + 按文件路径管理有界 LRU ITextModel 与滚动/光标视图状态，彻底消除切标签重建与模型泄漏
const models = new Map<string, monaco.editor.ITextModel>()
const viewStates = new Map<string, monaco.editor.ICodeEditorViewState | null>()
const lruOrder: string[] = []
let currentModelPath = ''

function themeName() {
  return props.theme === 'dark' ? 'vs-dark' : 'vs'
}

function effectiveLanguage(language: string, textLength: number): string {
  return textLength > LARGE_FILE_THRESHOLD_CHARS ? 'plaintext' : language
}

function touchLru(path: string) {
  const idx = lruOrder.indexOf(path)
  if (idx >= 0) lruOrder.splice(idx, 1)
  lruOrder.push(path)
}

function disposeModelByPath(path: string) {
  const model = models.get(path)
  if (model) {
    if (editor?.getModel() === model) {
      editor.setModel(null)
    }
    if (!model.isDisposed()) model.dispose()
    models.delete(path)
  }
  viewStates.delete(path)
  const idx = lruOrder.indexOf(path)
  if (idx >= 0) lruOrder.splice(idx, 1)
}

function evictOverflowModels(activePath: string) {
  while (models.size > MAX_CACHED_MODELS && lruOrder.length > 0) {
    const oldest = lruOrder.find((p) => p !== activePath)
    if (!oldest) break
    disposeModelByPath(oldest)
  }
}

function applyLargeFileOptions(isLarge: boolean) {
  editor?.updateOptions({
    folding: !isLarge,
    links: !isLarge,
    occurrencesHighlight: isLarge ? 'off' : 'singleFile',
    renderWhitespace: isLarge ? 'none' : 'selection',
    bracketPairColorization: { enabled: !isLarge },
  })
}

async function attachModelForPath(targetPath: string, value: string, language: string) {
  if (!editor) return

  const isLarge = value.length > LARGE_FILE_THRESHOLD_CHARS
  const lang = effectiveLanguage(language, value.length)
  if (!isLarge) {
    await ensureLanguageLoaded(lang)
  }
  // 异步加载语言期间如果用户又切到了别的文件，放弃过期挂载
  if (!editor || props.path !== targetPath) return

  if (currentModelPath && currentModelPath !== targetPath) {
    viewStates.set(currentModelPath, editor.saveViewState())
  }

  let model = models.get(targetPath)
  if (!model || model.isDisposed()) {
    const uri = monaco.Uri.parse(`file://${encodeURI(targetPath.startsWith('/') ? targetPath : `/${targetPath}`)}`)
    const existingByUri = monaco.editor.getModel(uri)
    if (existingByUri && !existingByUri.isDisposed()) {
      model = existingByUri
    } else {
      model = monaco.editor.createModel(value, lang, uri)
    }
    models.set(targetPath, model)
  }

  suppressingChange = true
  try {
    if (model.getValue() !== value) {
      model.setValue(value)
    }
    if (model.getLanguageId() !== lang) {
      monaco.editor.setModelLanguage(model, lang)
    }
    if (editor.getModel() !== model) {
      editor.setModel(model)
    }
    applyLargeFileOptions(isLarge)
    const savedView = viewStates.get(targetPath)
    if (savedView) editor.restoreViewState(savedView)
  } finally {
    suppressingChange = false
  }

  currentModelPath = targetPath
  touchLru(targetPath)
  evictOverflowModels(targetPath)
  applyRevealIfNeeded()
}

let lastAppliedRevealSeq = 0

function applyRevealIfNeeded() {
  const req = props.revealRequest
  if (!req || !editor || req.seq === lastAppliedRevealSeq || req.path !== currentModelPath) return
  const model = editor.getModel()
  if (!model || model.isDisposed()) return
  lastAppliedRevealSeq = req.seq
  const lineNumber = Math.max(1, Math.min(req.line, model.getLineCount()))
  editor.revealLineInCenter(lineNumber)
  editor.setPosition({ lineNumber, column: 1 })
  editor.focus()
}

onMounted(() => {
  if (!host.value) return

  editor = monaco.editor.create(host.value, {
    model: null,
    theme: themeName(),
    automaticLayout: true,
    largeFileOptimizations: true,
    minimap: { enabled: false },
    fontSize: 13,
    lineHeight: 20,
    scrollBeyondLastLine: false,
    tabSize: 2,
    renderWhitespace: 'selection',
    padding: { top: 12, bottom: 12 },
    // Monaco 自己渲染滚动条，CSS 覆盖不到，只能靠选项收窄（默认 14）
    scrollbar: { verticalScrollbarSize: 8, horizontalScrollbarSize: 8, useShadows: false },
  })

  editor.onDidChangeModelContent(() => {
    if (suppressingChange || !editor) return
    const value = editor.getValue()
    if (value !== props.modelValue) emit('update:modelValue', value)
  })

  editor.addCommand(monaco.KeyMod.CtrlCmd | monaco.KeyCode.KeyS, () => emit('save'))
  void (async () => {
    await attachModelForPath(props.path, props.modelValue, props.language)
    editor?.focus()
  })()
})

watch(
  () => props.path,
  (nextPath) => {
    if (nextPath) {
      void attachModelForPath(nextPath, props.modelValue, props.language)
    }
  }
)

watch(
  () => props.modelValue,
  (value) => {
    if (!editor || currentModelPath !== props.path) return
    const model = editor.getModel()
    if (!model || model.getValue() === value) return
    suppressingChange = true
    try {
      model.setValue(value)
      applyLargeFileOptions(value.length > LARGE_FILE_THRESHOLD_CHARS)
    } finally {
      suppressingChange = false
    }
  }
)

watch(
  () => props.language,
  async (language) => {
    const model = editor?.getModel()
    if (!model) return
    const lang = effectiveLanguage(language, model.getValueLength())
    await ensureLanguageLoaded(lang)
    if (!model.isDisposed() && model.getLanguageId() !== lang) {
      monaco.editor.setModelLanguage(model, lang)
    }
  }
)

watch(
  () => props.theme,
  () => monaco.editor.setTheme(themeName())
)

watch(
  () => props.revealRequest?.seq,
  () => applyRevealIfNeeded()
)

// 关闭标签时立即销毁对应的 ITextModel，防止内存堆积
watch(
  () => props.openPaths,
  (openList) => {
    const alive = new Set(openList)
    for (const cachedPath of Array.from(models.keys())) {
      if (!alive.has(cachedPath) && cachedPath !== props.path) {
        disposeModelByPath(cachedPath)
      }
    }
  }
)

onBeforeUnmount(() => {
  for (const cachedPath of Array.from(models.keys())) {
    disposeModelByPath(cachedPath)
  }
  editor?.dispose()
  editor = null
  currentModelPath = ''
})
</script>

<template>
  <div ref="host" class="monaco-host h-full w-full overflow-hidden" />
</template>
