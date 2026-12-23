<script setup lang="ts">
import { computed } from 'vue'
import { useMachine, normalizeProps } from '@zag-js/vue'

import { machine } from './number-input.machine'
import { connect } from './number-input.connect'
import { NumberInputProvider } from './number-input.context'

import type { NumberInputProps } from './number-input.machine'

const props = defineProps<NumberInputProps>()

const service = useMachine(machine, computed(() => ({
  ...props,
})))

const api = computed(() => {
  return connect(service, normalizeProps, props)
})

NumberInputProvider(api)
</script>

<template>
<!-- 我们把一个js对象中的属性给批量绑定到DOM元素上，这种方式可以更好控制DOM属性 -->
<!-- 如果所有逻辑都写在 Vue 模板中，就会逐渐将业务逻辑和 DOM 表现耦合在一起 -->
  <div v-bind="api.getRootProps()">
    <slot />
  </div>
</template>
