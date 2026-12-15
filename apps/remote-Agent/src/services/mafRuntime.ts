import {
  createMafClient,
  createUnavailableMafBridge,
  useRemoteHost,
  type MafBridge,
  type MafClient,
} from '@kiriyama-agent/remote-sdk'

let sharedClient: MafClient | null = null
let boundBridge: MafBridge | null = null
const bindListeners = new Set<(client: MafClient) => void>()
const settingsChangedListeners = new Set<() => void>()

export function bindMafRuntime(): MafClient {
  const host = useRemoteHost()
  const bridge = host?.ipc.maf
  if (bridge && bridge !== boundBridge) {
    boundBridge = bridge
    sharedClient = createMafClient(bridge)
    for (const listener of bindListeners) listener(sharedClient)
  }
  sharedClient ??= createMafClient(createUnavailableMafBridge())
  return sharedClient
}

export function getMafClient(): MafClient {
  sharedClient ??= createMafClient(createUnavailableMafBridge())
  return sharedClient
}

export function onMafRuntimeBound(listener: (client: MafClient) => void): () => void {
  bindListeners.add(listener)
  return () => {
    bindListeners.delete(listener)
  }
}

export function notifyMafSettingsChanged(): void {
  for (const listener of settingsChangedListeners) listener()
}

export function onMafSettingsChanged(listener: () => void): () => void {
  settingsChangedListeners.add(listener)
  return () => {
    settingsChangedListeners.delete(listener)
  }
}
