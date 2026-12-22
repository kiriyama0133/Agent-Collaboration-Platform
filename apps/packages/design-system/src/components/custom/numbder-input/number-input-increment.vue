<script setup lang="ts">
import { useNumberInputContext } from './number-input.context'

const api = useNumberInputContext()
</script>

<template>
  <button v-bind="api.getIncrementTriggerProps()">
    <slot>+</slot>
  </button>
</template>
