# Technical Teaching 导师技能插件

通过 `read_skill` 渐进式披露机制向 **Chat** 与 **Agent** 注入软件工程技术导师讲解规范（`technical-teaching`）：

- 平时不消耗额外上下文 Token；
- 当你在对话中说「给我讲解一下……」「带我读一下这段源码」「分析一下这个性能瓶颈」时，模型会自动调用 `read_skill(skill_name="technical-teaching")` 加载完整规范，并按先整体后局部、沿真实调用链、What/Why/How 与工程权衡的方式回答。
