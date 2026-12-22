import { createMachine } from '@zag-js/core'
import type { EventObject, Service } from '@zag-js/core'

// props
export interface NumberInputProps {
  id?: string
  value?: number
  defaultValue?: number
  min?: number
  max?: number
  step?: number
  disabled?: boolean
  onValueChange?: (details: {value: number}) => void
}

// machine schema
export interface NumberInputSchema {
  state: 'idle' | 'focused'
  props: NumberInputProps
  // inline data
  context: {
    value: number
    inputValue: string
  }
  // EventObject
  event: EventObject
  // action
  action:
    | 'setInputValue'
    | 'commitInputValue'
    | 'increment'
    | 'decrement'
    | 'reset'
  guard:
    | 'canIncrement'
    | 'canDecrement'
  computed: {
    canIncrement: boolean
    canDecrement: boolean
  }
}

export type NumberInputEvent =
  | (EventObject & {
      type: 'INPUT.CHANGE'
      value: string
    })
  | (EventObject & {
      type: 'INPUT.COMMIT'
    })
  | (EventObject & {
      type: 'FOCUS'
    })
  | (EventObject & {
      type: 'BLUR'
    })
  | (EventObject & {
      type: 'INCREMENT'
    })
  | (EventObject & {
      type: 'DECREMENT'
    })
  | (EventObject & {
      type: 'RESET'
    })

// data resovle
function getPrecision(value: number): number {
  const str = String(value)

  if (str.includes('e-')) {
    return Number(str.split('e-')[1])
  }

  return str.split('.')[1]?.length ?? 0
}

// 根据 step 的精度修正浮点数计算误差
function normalizeValue(value: number, step: number): number {
  const precision = getPrecision(step)

  return Number(value.toFixed(precision))
}

// 限制数值在 min 和 max 范围内
function clampValue(
  value: number,
  min: number,
  max: number,
): number {
  return Math.min(max, Math.max(min, value))
}

// machine create
export const machine = createMachine<NumberInputSchema>({

  // 4.1 规范化 Props
  props({ props }) {
    return {
      min: Number.NEGATIVE_INFINITY,
      max: Number.POSITIVE_INFINITY,
      step: 1,
      defaultValue: 0,
      disabled: false,
      ...props,
    }
  },

  // 4.2 初始状态
  initialState() {
    return 'idle'
  },

  // 4.3 定义响应式 Context
  context({ prop, bindable }) {
    return {
      // 已确认的数字
      value: bindable<number>(() => ({
        defaultValue: prop('defaultValue') ?? 0,
        value: prop('value'),

        // 数值发生变化时通知外部
        onChange(value) {
          prop('onValueChange')?.({ value })
        },
      })),

      // 输入框正在编辑的字符串
      inputValue: bindable<string>(() => ({
        defaultValue: String(prop('value') ?? prop('defaultValue') ?? 0),
      })),
    }
  },

  // 4.4 派生状态
  computed: {
    canIncrement({ context, prop }) {
      return (
        !prop('disabled') &&
        context.get('value') < (prop('max') ?? Infinity)
      )
    },

    canDecrement({ context, prop }) {
      return (
        !prop('disabled') &&
        context.get('value') > (prop('min') ?? -Infinity)
      )
    },
  },

  // 4.5 状态转换
  states: {
    idle: {
      on: {
        FOCUS: {
          target: 'focused',
        },
      },
    },

    focused: {
      on: {
        BLUR: {
          target: 'idle',
          actions: ['commitInputValue'],
        },
      },
    },
  },

  // 4.6 全局事件
  on: {
    'INPUT.CHANGE': {
      actions: ['setInputValue'],
    },

    'INPUT.COMMIT': {
      actions: ['commitInputValue'],
    },

    INCREMENT: {
      guard: 'canIncrement',
      actions: ['increment'],
    },

    DECREMENT: {
      guard: 'canDecrement',
      actions: ['decrement'],
    },

    RESET: {
      actions: ['reset'],
    },
  },

  // 4.7 Guard 和 Action 的具体实现
  implementations: {
    guards: {
      canIncrement({ computed }) {
        return computed('canIncrement')
      },

      canDecrement({ computed }) {
        return computed('canDecrement')
      },
    },

    actions: {
      // 修改正在编辑的字符串
      setInputValue({ context, event }) {
        if (event.type !== 'INPUT.CHANGE') return
        const value = event.value
        context.set('inputValue', value)
      },

      // 增加数值
      increment({ context, prop }) {
        const current = context.get('value')
        const step = prop('step') ?? 1
        const min = prop('min') ?? -Infinity
        const max = prop('max') ?? Infinity

        const next = normalizeValue(
          clampValue(current + step, min, max),
          step,
        )

        context.set('value', next)
        context.set('inputValue', String(next))
      },

      // 减少数值
      decrement({ context, prop }) {
        const current = context.get('value')
        const step = prop('step') ?? 1
        const min = prop('min') ?? -Infinity
        const max = prop('max') ?? Infinity

        const next = normalizeValue(
          clampValue(current - step, min, max),
          step,
        )

        context.set('value', next)
        context.set('inputValue', String(next))
      },

      // 将字符串提交为数字
      commitInputValue({ context, prop }) {
        const raw = context.get('inputValue').trim()

        // 空字符串或非法数字：恢复原来的数值
        if (raw === '') {
          context.set('inputValue', String(context.get('value')))
          return
        }

        const parsed = Number(raw)

        if (!Number.isFinite(parsed)) {
          context.set('inputValue', String(context.get('value')))
          return
        }

        const min = prop('min') ?? -Infinity
        const max = prop('max') ?? Infinity
        const step = prop('step') ?? 1

        const next = normalizeValue(
          clampValue(parsed, min, max),
          step,
        )

        context.set('value', next)
        context.set('inputValue', String(next))
      },

      // 恢复初始值
      reset({ context }) {
        const initial = context.initial('value')

        context.set('value', initial)
        context.set('inputValue', String(initial))
      },
    },
  },
})
