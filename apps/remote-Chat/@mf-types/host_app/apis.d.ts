
    export type RemoteKeys = 'host_app/globalStore';
    type PackageType<T> = T extends 'host_app/globalStore' ? typeof import('host_app/globalStore') :any;