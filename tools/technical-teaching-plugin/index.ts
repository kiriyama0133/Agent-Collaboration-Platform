import { definePlugin } from '@kiriyama-agent/plugin-tool'

export const technicalTeachingPlugin = definePlugin({
  manifest: {
    id: 'com.kiriyama.technical-teaching',
    name: 'Technical Teaching 导师技能',
    version: '1.0.0',
    description:
      '当用户要求讲解技术概念、原理、源码、架构设计或性能优化时，按需加载自顶向下的软件工程导师式讲解规范。',
    icon: 'icon.svg',
    author: 'Kiriyama Agent',
    runtime: 'browser',
    platforms: ['desktop', 'browser'],
    appIds: ['*'],
    config: [],
    skills: [
      {
        name: 'technical-teaching',
        description:
          '当用户提出「给我讲解一下…」「解释一下原理」「带我读这段源码」「分析这个架构/性能问题」等技术讲解、学习或深度剖析需求时调用，按先整体后局部、沿真实执行链路、What/Why/How 与工程权衡的方式进行导师式讲解。',
        file: 'skills/technical-teaching.md',
        mode: 'on-demand',
      },
    ],
  },
})

export default technicalTeachingPlugin
