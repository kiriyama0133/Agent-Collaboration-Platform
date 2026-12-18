import { defineUiExtension, type ComposerToolbarSlotContext } from '@kiriyama-agent/plugin-tool/ui'
import AgentCanvasPicker from './AgentCanvasPicker.vue'

export const OPENPENCIL_BRIDGE_CAPABILITY_ID = 'com.kiriyama.openpencil.bridge'

export const openpencilAgentCanvasPickerExtension = defineUiExtension<ComposerToolbarSlotContext>({
  id: 'agent-canvas-picker',
  slot: 'composer:toolbar',
  appIds: ['remote-agent'],
  order: 20,
  component: AgentCanvasPicker,
})
