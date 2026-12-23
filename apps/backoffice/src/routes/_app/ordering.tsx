import { createFileRoute } from '@tanstack/react-router';
import { OrderingPage } from '../../features/ordering/ordering-page';
import { requirePermission } from '../../shared/session';

export const Route = createFileRoute('/_app/ordering')({
  staticData: { crumb: 'Ordering' },
  beforeLoad: requirePermission('stores.read'),
  component: OrderingPage,
});
