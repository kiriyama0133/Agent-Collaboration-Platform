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
        'data-scope': 'number-input',
        'data-part': 'root',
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
