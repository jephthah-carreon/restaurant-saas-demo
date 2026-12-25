import { createFileRoute } from '@tanstack/react-router';
import { requirePermission } from '../../shared/session';

export const Route = createFileRoute('/_app/customers')({
  staticData: { crumb: 'Customers' },
  beforeLoad: requirePermission('customers.read'),
});
