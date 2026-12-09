<script setup lang="ts">
import { onBeforeUnmount, onMounted, ref, watch } from 'vue'
import * as monaco from 'monaco-editor/editor'

// 语言服务：补全 / 诊断 / 格式化
import 'monaco-editor/language/json/monaco.contribution'
import 'monaco-editor/language/css/monaco.contribution'
import 'monaco-editor/language/html/monaco.contribution'
import 'monaco-editor/language/typescript/monaco.contribution'

// 语言注册 + 语法高亮
import 'monaco-editor/languages/definitions/typescript/register'
import 'monaco-editor/languages/definitions/javascript/register'
import 'monaco-editor/languages/definitions/css/register'
import 'monaco-editor/languages/definitions/html/register'
import 'monaco-editor/languages/definitions/markdown/register'
import 'monaco-editor/languages/definitions/scss/register'
import 'monaco-editor/languages/definitions/less/register'
import 'monaco-editor/languages/definitions/shell/register'
import 'monaco-editor/languages/definitions/python/register'
import 'monaco-editor/languages/definitions/csharp/register'
import 'monaco-editor/languages/definitions/go/register'
import 'monaco-editor/languages/definitions/rust/register'
import 'monaco-editor/languages/definitions/java/register'
import 'monaco-editor/languages/definitions/ini/register'
import 'monaco-editor/languages/definitions/xml/register'
import 'monaco-editor/languages/definitions/yaml/register'
import 'monaco-editor/languages/definitions/sql/register'

import editorWorker from 'monaco-editor/editor/editor.worker?worker'
import jsonWorker from 'monaco-editor/language/json/json.worker?worker'
import cssWorker from 'monaco-editor/language/css/css.worker?worker'
import htmlWorker from 'monaco-editor/language/html/html.worker?worker'
import tsWorker from 'monaco-editor/language/typescript/ts.worker?worker'

/**
 * worker 必须在创建 editor 之前注册好，且只能在主线程做一次。
 * 用 ?worker 让 Vite 自己产出 worker 入口——写死 URL 在联邦场景下会指错 origin。
 */
type MonacoEnvironmentLike = {
  getWorker: (workerId: string, label: string) => Worker
}

;(globalThis as { MonacoEnvironment?: MonacoEnvironmentLike }).MonacoEnvironment = {
  getWorker(_workerId, label) {
    if (label === 'json') return new jsonWorker()
    if (label === 'css' || label === 'scss' || label === 'less') return new cssWorker()
    if (label === 'html' || label === 'handlebars' || label === 'razor') return new htmlWorker()
    if (label === 'typescript' || label === 'javascript') return new tsWorker()
    return new editorWorker()
  },
}

const props = defineProps<{
  modelValue: string
  language: string
  theme: 'light' | 'dark'
}>()

const emit = defineEmits<{
  'update:modelValue': [value: string]
  save: []
}>()

const host = ref<HTMLDivElement>()
let editor: monaco.editor.IStandaloneCodeEditor | null = null

function themeName() {
  return props.theme === 'dark' ? 'vs-dark' : 'vs'
}

onMounted(() => {
  if (!host.value) return

  editor = monaco.editor.create(host.value, {
    value: props.modelValue,
    language: props.language,
    theme: themeName(),
    automaticLayout: true,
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
    const value = editor?.getValue() ?? ''
    if (value !== props.modelValue) emit('update:modelValue', value)
  })

  editor.addCommand(monaco.KeyMod.CtrlCmd | monaco.KeyCode.KeyS, () => emit('save'))
  editor.focus()
})

watch(
  () => props.modelValue,
  (value) => {
    if (editor && value !== editor.getValue()) editor.setValue(value)
  }
)

watch(
  () => props.language,
  (language) => {
    const model = editor?.getModel()
    if (model) monaco.editor.setModelLanguage(model, language)
  }
)

watch(
  () => props.theme,
  () => monaco.editor.setTheme(themeName())
)

onBeforeUnmount(() => {
  editor?.dispose()
  editor = null
})
</script>

<template>
  <div ref="host" class="monaco-host h-full w-full overflow-hidden" />
</template>
