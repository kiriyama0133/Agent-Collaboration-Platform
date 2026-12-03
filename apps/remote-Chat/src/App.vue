<script setup lang="ts">
import { Toaster } from '@agent/design-system'
import ChatApp from './components/ChatApp.vue'
</script>

<template>
  <div class="h-screen w-full bg-background text-foreground">
    <ChatApp />
    <Toaster />
  </div>
</template>
