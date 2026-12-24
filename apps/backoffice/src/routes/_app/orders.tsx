import { createFileRoute } from '@tanstack/react-router';
import { requirePermission } from '../../shared/session';

export const Route = createFileRoute('/_app/orders')({
  staticData: { crumb: 'Orders' },
  beforeLoad: requirePermission('orders.read'),
});
