<script setup lang="ts">
defineProps<{
  title: string
}>()
</script>

<template>
  <section class="border-b border-border/70 px-3 py-3">
    <div class="mb-2 flex items-center justify-between gap-2">
      <h3 class="text-[11px] font-semibold tracking-wide text-foreground/90">
        {{ title }}
      </h3>
      <div class="flex items-center gap-1">
        <slot name="actions" />
      </div>
    </div>
    <slot />
  </section>
</template>
