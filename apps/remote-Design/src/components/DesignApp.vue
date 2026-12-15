<script setup lang="ts">
import { provideEditor } from '@open-pencil/vue'
import { bindMafRuntime } from '../services/mafRuntime'
import { getDesignEditor } from '../stores/designStore'
import DesignWorkspace from './DesignWorkspace.vue'

bindMafRuntime()

// Vue 3 的 inject 只向祖先查找，因此将 provideEditor 放在外层壳组件中，
// 确保子组件 DesignWorkspace 内的 useEditorKeyboard / CanvasRoot / 设计原语均可正常注入
provideEditor(getDesignEditor())
</script>

<template>
  <DesignWorkspace />
</template>
