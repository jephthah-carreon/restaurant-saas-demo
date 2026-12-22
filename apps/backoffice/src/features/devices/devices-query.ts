import type { BackofficeSchemas } from '@demo/api-client/backoffice';
import { queryOptions } from '@tanstack/react-query';
import { backoffice, read } from '../../shared/api';

export type Device = BackofficeSchemas['DeviceResponse'];
export type DeviceList = BackofficeSchemas['DeviceListResponse'];

export function devicesQuery() {
  return queryOptions({
    queryKey: ['devices'] as const,
    queryFn: async () => read(await backoffice.GET('/api/backoffice/devices')),
  });
}

export const typeNames: Record<Device['type'], string> = { pos: 'POS', kiosk: 'Kiosk' };

export const statusNames: Record<Device['status'], string> = {
  unpaired: 'Waiting to pair',
  active: 'Active',
  disabled: 'Disabled',
};
