import { type ClassValue, clsx } from 'clsx'
import { twMerge } from 'tailwind-merge'

/**
 * Merges Tailwind CSS classes using clsx and tailwind-merge (shadcn-ui convention).
 */
export function cn(...inputs: ClassValue[]) {
  return twMerge(clsx(inputs))
}
