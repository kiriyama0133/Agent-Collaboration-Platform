import { inject, provide } from 'vue'

type CreateContextReturn<T> = [
  (value: T) => void,
  (fallback?: T) => T,
  symbol,
]

export function createContext<T>(
  id: string,
): CreateContextReturn<T> {
  const contextId = Symbol(id)

  const provider = (value: T) => {
    provide(contextId, value)
  }

  const consumer = (fallback?: T) => {
    return inject(contextId, fallback)
  }

  return [provider, consumer, contextId] as CreateContextReturn<T>
}
