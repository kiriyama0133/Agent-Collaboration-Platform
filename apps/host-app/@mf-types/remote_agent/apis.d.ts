
    export type RemoteKeys = 'remote_agent/AgentApp' | 'remote_agent/AgentSidebar' | 'remote_agent/App';
    type PackageType<T> = T extends 'remote_agent/App' ? typeof import('remote_agent/App') :T extends 'remote_agent/AgentSidebar' ? typeof import('remote_agent/AgentSidebar') :T extends 'remote_agent/AgentApp' ? typeof import('remote_agent/AgentApp') :any;