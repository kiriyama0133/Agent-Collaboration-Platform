<script setup lang="ts">
import { Toaster as ArkToaster, Toast as ArkToast } from '@ark-ui/vue/toast'
import { AlertTriangle, CheckCircle2, Info, LoaderCircle, X, XCircle } from 'lucide-vue-next'
import { toaster } from './toaster'

const tones = {
  success: {
    icon: CheckCircle2,
    badge: 'bg-emerald-500/10 text-emerald-600 dark:text-emerald-400',
    spin: false,
  },
  error: {
    icon: XCircle,
    badge: 'bg-destructive/10 text-destructive',
    spin: false,
  },
  warning: {
    icon: AlertTriangle,
    badge: 'bg-amber-500/10 text-amber-600 dark:text-amber-400',
    spin: false,
  },
  loading: {
    icon: LoaderCircle,
    badge: 'bg-muted text-muted-foreground',
    spin: true,
  },
  default: {
    icon: Info,
    badge: 'bg-primary/10 text-primary',
    spin: false,
  },
} as const

function toneOf(type: string | undefined) {
  return type && type in tones ? tones[type as keyof typeof tones] : tones.default
}
</script>

<template>
  <ArkToaster
    :toaster="toaster"
    class="fixed right-4 bottom-4 z-100 flex w-[min(92vw,24rem)] flex-col gap-2.5 outline-none"
  >
    <template #default="{ title, description, closable, type }">
      <ArkToast.Root
        class="group relative flex w-full animate-toast-in items-start gap-3 rounded-xl border border-border/70 bg-popover p-3.5 text-popover-foreground shadow-lg shadow-black/5"
      >
        <span
          class="flex size-7 shrink-0 items-center justify-center rounded-full"
          :class="toneOf(type).badge"
        >
          <component
            :is="toneOf(type).icon"
            class="size-4"
            :class="toneOf(type).spin ? 'animate-spin' : ''"
          />
        </span>

        <div class="min-w-0 flex-1 space-y-1">
          <ArkToast.Title v-if="title" class="text-[13px] leading-snug font-semibold">
            {{ title }}
          </ArkToast.Title>
          <ArkToast.Description
            v-if="description"
            class="text-xs leading-relaxed break-words text-muted-foreground"
          >
            {{ description }}
          </ArkToast.Description>
        </div>

        <ArkToast.CloseTrigger
          v-if="closable"
          class="flex size-6 shrink-0 cursor-pointer items-center justify-center rounded-md text-muted-foreground/70 transition-colors hover:bg-accent hover:text-accent-foreground"
        >
          <X class="size-3.5" />
        </ArkToast.CloseTrigger>
      </ArkToast.Root>
    </template>
  </ArkToaster>
</template>
