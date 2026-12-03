
    export type RemoteKeys = 'remote_tools/ToolsApp' | 'remote_tools/App';
    type PackageType<T> = T extends 'remote_tools/App' ? typeof import('remote_tools/App') :T extends 'remote_tools/ToolsApp' ? typeof import('remote_tools/ToolsApp') :any;