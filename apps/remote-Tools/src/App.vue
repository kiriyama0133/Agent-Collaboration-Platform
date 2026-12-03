<script setup lang="ts">
import { Toaster } from '@agent/design-system'
import ToolsApp from './components/ToolsApp.vue'
</script>

<template>
  <main class="h-screen w-screen overflow-hidden bg-background text-foreground">
    <ToolsApp />
    <Toaster />
  </main>
</template>
