<script setup lang="ts">
import { useNumberInputContext } from './number-input.context'

const api = useNumberInputContext()
</script>

<template>
  <input v-bind="api.getInputProps()" />
</template>
