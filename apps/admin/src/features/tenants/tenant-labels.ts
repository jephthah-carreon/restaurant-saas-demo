import type { PlatformSchemas } from '@demo/api-client/platform';

export type Market = PlatformSchemas['Market'];

export const marketNames: Record<Market, string> = { us: 'US', au: 'Australia and New Zealand' };

export const statusNames: Record<PlatformSchemas['TenantStatus'], string> = {
  active: 'Active',
  suspended: 'Suspended',
  deleted: 'Deleted',
};
