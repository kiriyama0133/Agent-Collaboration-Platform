/** 一个 agent 项目。文件内容在独立的存储根里，这里只存身份信息。 */
export interface AgentProject {
  id: string
  name: string
  /** ISO 时间戳，列表按它倒序 */
  createdAt: string
}

/**
 * 项目清单端口。web 用应用根下的 projects.json，desktop 可以用应用配置目录——
 * 上层拿到的都是同一份列表，不知道清单存在哪里。
 */
export interface ProjectStore {
  list(): Promise<AgentProject[]>
  create(name: string): Promise<AgentProject>
  rename(id: string, name: string): Promise<void>
  remove(id: string): Promise<void>
}
