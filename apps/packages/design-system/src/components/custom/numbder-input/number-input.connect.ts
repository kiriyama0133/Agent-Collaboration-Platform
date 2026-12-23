import type { Service } from '@zag-js/core'
import type { NormalizeProps, PropTypes } from '@zag-js/types'

import type {
  NumberInputSchema,
  NumberInputProps,
} from './number-input.machine'

export function connect<T extends PropTypes>(
  service: Service<NumberInputSchema>,
  normalize: NormalizeProps<T>,
  props: NumberInputProps,
) {
  const { context, send } = service

  const value = context.get('value')
  const inputValue = context.get('inputValue')

  const canIncrement =
    !props.disabled &&
    value < (props.max ?? Infinity)

  const canDecrement =
    !props.disabled &&
    value > (props.min ?? -Infinity)

  return {
    value,
    inputValue,
    canIncrement,
    canDecrement,

    getRootProps() {
      return normalize.element({
        id: props.id,
        // 这两个属性是arkui /zag.js体系里重要的标识约定，属于HTML的自定义数据属性
        // 它们主要用于组件的身份识别；组件内部部件识别；CSS样式选择；自动化测试和DOM查询
        'data-scope': 'number-input',
        // 这个是表示当前DOM元素属于哪个组件
        'data-part': 'root',
        // 表示这个组件在内部承担什么角色
      })
    },

    getInputProps() {
      return normalize.input({
        value: inputValue,
        disabled: props.disabled,
        'aria-valuenow': value,

        onFocus() {
          send({ type: 'FOCUS' })
        },

        onBlur() {
          send({ type: 'BLUR' })
        },

        onInput(event) {
          const target = event.target as HTMLInputElement

          send({
            type: 'INPUT.CHANGE',
            value: target.value,
          })
        },

        onChange() {
          send({ type: 'INPUT.COMMIT' })
        },
      })
    },

    getIncrementTriggerProps() {
      return normalize.button({
        type: 'button',
        disabled: !canIncrement,

        onClick() {
          send({ type: 'INCREMENT' })
        },
      })
    },

    getDecrementTriggerProps() {
      return normalize.button({
        type: 'button',
        disabled: !canDecrement,

        onClick() {
          send({ type: 'DECREMENT' })
        },
      })
    },
  }
}

export type NumberInputApi = ReturnType<typeof connect>
