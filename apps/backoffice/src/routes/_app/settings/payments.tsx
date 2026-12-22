import { createFileRoute } from '@tanstack/react-router';
import { PaymentsPage } from '../../../features/payments/payments-page';
import { paymentsQuery } from '../../../features/payments/payments-query';
import { requirePermission } from '../../../shared/session';

export const Route = createFileRoute('/_app/settings/payments')({
  staticData: { crumb: 'Payments' },
  beforeLoad: requirePermission('settings.read'),
  loader: ({ context: { queryClient } }) => queryClient.ensureQueryData(paymentsQuery()),
  component: PaymentsPage,
});
