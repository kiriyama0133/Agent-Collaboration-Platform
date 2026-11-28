import { type HubConnection } from '@agent/api-client';
export declare function ensureConnection(): Promise<HubConnection>;
export declare function getConnection(): HubConnection | null;
export declare function closeConnection(): Promise<void>;
