import { createFileRoute } from '@tanstack/react-router';
import {
  CustomerDetailsSettings,
  customerDetailsSettingsQuery,
} from '../../../features/settings/customer-details-settings';
import { requirePermission } from '../../../shared/session';

export const Route = createFileRoute('/_app/settings/customer-details')({
  staticData: { crumb: 'Customer details' },
  beforeLoad: requirePermission('settings.read'),
  loader: ({ context: { queryClient } }) =>
    queryClient.ensureQueryData(customerDetailsSettingsQuery()),
  component: CustomerDetailsPage,
});

function CustomerDetailsPage() {
  return (
    <div className="flex max-w-2xl flex-col gap-6">
      <h1 className="text-2xl font-semibold">Customer details</h1>
      <CustomerDetailsSettings />
    </div>
  );
}
