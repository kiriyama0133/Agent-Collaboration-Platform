
    export type RemoteKeys = 'remote_chat/ChatApp' | 'remote_chat/ChatSidebar' | 'remote_chat/App';
    type PackageType<T> = T extends 'remote_chat/App' ? typeof import('remote_chat/App') :T extends 'remote_chat/ChatSidebar' ? typeof import('remote_chat/ChatSidebar') :T extends 'remote_chat/ChatApp' ? typeof import('remote_chat/ChatApp') :any;