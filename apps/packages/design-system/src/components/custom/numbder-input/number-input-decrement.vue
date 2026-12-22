<script setup lang="ts">
import { useNumberInputContext } from './number-input.context'

const api = useNumberInputContext()
</script>

<template>
  <button v-bind="api.getDecrementTriggerProps()">
    <slot>-</slot>
  </button>
</template>
