import type { ComputedRef } from 'vue'
import { createContext } from '@/utils/create-context'

import type { NumberInputApi } from './number-input.connect'

export interface UseNumberInputContext
  extends ComputedRef<NumberInputApi> {}

export const [
  NumberInputProvider,
  useNumberInputContext,
] = createContext<UseNumberInputContext>('NumberInputContext')
