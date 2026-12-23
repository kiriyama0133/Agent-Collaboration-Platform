<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import type { DatabaseEngine } from '@agent/platform'
import { Database } from 'lucide-vue-next'
import { getDatabaseEngineMeta } from '../composables/useDatabaseConnection'

const props = withDefaults(
  defineProps<{
    engine: DatabaseEngine
    sizeClass?: string
  }>(),
  {
    sizeClass: 'size-4',
  }
)

const failed = ref(false)
const meta = computed(() => getDatabaseEngineMeta(props.engine))

watch(
  () => props.engine,
  () => {
    failed.value = false
  }
)
</script>

<template>
  <img
    v-if="!failed"
    :src="meta.iconUrl"
    :alt="meta.label"
    :class="[props.sizeClass, 'shrink-0 object-contain']"
    loading="lazy"
    referrerpolicy="no-referrer"
    @error="failed = true"
  />
  <Database v-else :class="[props.sizeClass, 'shrink-0 text-primary']" />
</template>
