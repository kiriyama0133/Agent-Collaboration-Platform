/** 宿主侧读到的环境变量。来源：apps/host-app/.env.*（各应用共享同一份） */
export const hostConfig = {
  remoteChatOrigin: (import.meta.env.VITE_REMOTE_CHAT_URL ?? '').replace(/\/+$/, ''),
  remoteAgentOrigin: (import.meta.env.VITE_REMOTE_AGENT_URL ?? '').replace(/\/+$/, ''),
  remoteToolsOrigin: (import.meta.env.VITE_REMOTE_TOOLS_URL ?? '').replace(/\/+$/, ''),
  remoteDesignOrigin: (import.meta.env.VITE_REMOTE_DESIGN_URL ?? '').replace(/\/+$/, ''),
}
