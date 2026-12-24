import { defineUiExtension } from '@kiriyama-agent/plugin-tool/ui'
import RagDocPicker from './RagDocPicker.vue'

export const RAG_SEARCH_CAPABILITY_ID = 'com.kiriyama.rag.search'

export const ragDocPickerExtension = defineUiExtension({
  id: 'rag-doc-picker',
  slot: 'composer:toolbar',
  appIds: ['*'],
  order: 30,
  component: RagDocPicker,
})
