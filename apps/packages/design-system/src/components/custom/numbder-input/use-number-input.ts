import { computed, useId } from 'vue'
import { useMachine, normalizeProps } from '@zag-js/vue'

import { machine } from './number-input.machine'
import { connect } from './number-input.connect'
import type { NumberInputProps } from './number-input.machine'

export function useNumberInput(props: NumberInputProps) {
  const id = useId()

  // 1. 创建 Machine Service
  const service = useMachine(
    machine,
    computed(() => ({
      ...props,
      id: props.id ?? id,
    })),
  )

  // 2. 将 Service 转换为响应式组件 API
  const api = computed(() => {
    return connect(service, normalizeProps, props)
  })

  return api
}
