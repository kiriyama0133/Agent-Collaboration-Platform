import { ref } from 'vue'
import { defineRemoteStore } from '@kiriyama-agent/remote-sdk'

export const useSampleStore = defineRemoteStore('remote-sample', 'workspace', () => {
  const count = ref(0)
  const note = ref('Hello from dynamically installed remote micro-app!')
  const showTopDock = ref(true)
  const pinTopDockGlobally = ref(false)

  function increment() {
    count.value += 1
  }

  function reset() {
    count.value = 0
  }

  return {
    count,
    note,
    showTopDock,
    pinTopDockGlobally,
    increment,
    reset,
  }
})
