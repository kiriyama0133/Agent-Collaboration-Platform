/** 一个 agent 项目。文件内容在独立的存储根里，这里只存身份信息。 */
export interface AgentProject {
  id: string
  name: string
  /** 桌面端项目的本地工作目录绝对路径（CWD），Web 端无物理路径时缺省 */
  path?: string
  /** ISO 时间戳，列表按它倒序 */
  createdAt: string
}

/**
 * 项目清单端口。web 用应用根下的 projects.json，desktop 存 sqlite——
 * 上层拿到的都是同一份列表，不知道清单存在哪里。
 */
export interface ProjectStore {
  list(): Promise<AgentProject[]>
  /** 返回 null 表示用户取消了选择（desktop 新建项目要弹目录选择框） */
  create(name: string): Promise<AgentProject | null>
  rename(id: string, name: string): Promise<void>
  remove(id: string): Promise<void>
}
