<script setup lang="ts">
import { Toaster } from '@agent/design-system'
import DesignApp from './components/DesignApp.vue'
</script>

<template>
  <main class="h-screen w-screen overflow-hidden bg-background text-foreground">
    <DesignApp />
    <Toaster />
  </main>
</template>
