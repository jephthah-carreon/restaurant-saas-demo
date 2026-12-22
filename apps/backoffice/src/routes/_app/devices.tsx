import { createFileRoute } from '@tanstack/react-router';
import { DevicesPage } from '../../features/devices/devices-page';
import { devicesQuery } from '../../features/devices/devices-query';
import { requirePermission } from '../../shared/session';

export const Route = createFileRoute('/_app/devices')({
  staticData: { crumb: 'Devices' },
  beforeLoad: requirePermission('devices.manage'),
  loader: ({ context: { queryClient } }) => queryClient.ensureQueryData(devicesQuery()),
  component: DevicesPage,
});
