<script setup lang="ts">
import { computed, provide } from 'vue'
import { useMachine, normalizeProps } from '@zag-js/vue'

import { machine } from './number-input.machine'
import { connect } from './number-input.connect'
import { numberInputContextKey } from './number-input.context'

import type { NumberInputProps } from './number-input.machine'

const props = defineProps<NumberInputProps>()

const service = useMachine(machine, computed(() => ({
  ...props,
})))

const api = computed(() => {
  return connect(service, normalizeProps, props)
})

provide(numberInputContextKey, api)
</script>

<template>
  <div v-bind="api.getRootProps()">
    <slot />
  </div>
</template>
