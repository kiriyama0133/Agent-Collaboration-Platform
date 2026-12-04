
    export type RemoteKeys = 'remote_design/DesignApp' | 'remote_design/DesignSidebar' | 'remote_design/App';
    type PackageType<T> = T extends 'remote_design/App' ? typeof import('remote_design/App') :T extends 'remote_design/DesignSidebar' ? typeof import('remote_design/DesignSidebar') :T extends 'remote_design/DesignApp' ? typeof import('remote_design/DesignApp') :any;