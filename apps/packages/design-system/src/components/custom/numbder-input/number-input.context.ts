import {
  inject,
  type ComputedRef,
  type InjectionKey,
} from 'vue'

import type { NumberInputApi } from './number-input.connect'

// 定义上下文的类型
export const numberInputContextKey: InjectionKey<
  ComputedRef<NumberInputApi>
> = Symbol('NumberInputContext')

// 子组件通过这个 Hook 获取上下文
export function useNumberInputContext() {
  const context = inject(numberInputContextKey)

  if (!context) {
    throw new Error(
      'NumberInput components must be used within NumberInput.Root',
    )
  }

  return context
}
