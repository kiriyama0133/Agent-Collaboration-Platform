<script setup lang="ts">
import { Toaster as ArkToaster, Toast as ArkToast } from '@ark-ui/vue/toast'
import { AlertTriangle, CheckCircle2, Info, LoaderCircle, X, XCircle } from 'lucide-vue-next'
import { toaster } from './toaster'

const icons = {
  success: CheckCircle2,
  error: XCircle,
  warning: AlertTriangle,
  loading: LoaderCircle,
  info: Info,
} as const

function iconOf(type: string | undefined) {
  return type && type in icons ? icons[type as keyof typeof icons] : Info
}
</script>

<template>
  <ArkToaster :toaster="toaster">
    <template #default="{ title, description, action, closable, type }">
      <ArkToast.Root>
        <ArkToast.Title v-if="title">
          <component :is="iconOf(type)" class="toast-indicator" :data-type="type ?? 'info'" />
          <span>{{ title }}</span>
        </ArkToast.Title>

        <ArkToast.Description v-if="description">
          {{ description }}
        </ArkToast.Description>

        <ArkToast.ActionTrigger v-if="action">
          {{ action.label }}
        </ArkToast.ActionTrigger>

        <ArkToast.CloseTrigger v-if="closable !== false">
          <X class="size-4 shrink-0" />
        </ArkToast.CloseTrigger>
      </ArkToast.Root>
    </template>
  </ArkToaster>
</template>
