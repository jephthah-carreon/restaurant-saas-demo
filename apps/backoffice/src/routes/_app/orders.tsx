import { createFileRoute } from '@tanstack/react-router';
import { LiveBoardPage } from '../../features/orders/live-board-page';
import { requirePermission } from '../../shared/session';

export const Route = createFileRoute('/_app/orders')({
  staticData: { crumb: 'Orders' },
  beforeLoad: requirePermission('orders.read'),
  component: LiveBoardPage,
});
