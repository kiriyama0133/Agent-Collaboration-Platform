import { defineUiExtension } from '@kiriyama-agent/plugin-tool/ui'
import AgentCanvasPicker from './AgentCanvasPicker.vue'
import StudyKnowledgeMapAction from './StudyKnowledgeMapAction.vue'

export const OPENPENCIL_BRIDGE_CAPABILITY_ID = 'com.kiriyama.openpencil.bridge'

export const openpencilAgentCanvasPickerExtension = defineUiExtension({
  id: 'agent-canvas-picker',
  slot: 'composer:toolbar',
  appIds: ['remote-agent'],
  order: 20,
  component: AgentCanvasPicker,
})

export const openpencilStudyKnowledgeMapExtension = defineUiExtension({
  id: 'study-knowledge-map-action',
  slot: 'study:header-actions',
  appIds: ['remote-agent'],
  order: 10,
  component: StudyKnowledgeMapAction,
})
