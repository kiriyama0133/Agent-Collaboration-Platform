<script setup lang="ts">
import { provideRemoteHost, type RemoteHostContext } from '@kiriyama-agent/remote-sdk'

const props = defineProps<{
  context: RemoteHostContext
}>()

provideRemoteHost(props.context)
</script>

<template>
  <slot />
</template>
