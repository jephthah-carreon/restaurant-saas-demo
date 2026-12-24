import { createFileRoute } from '@tanstack/react-router';
import { AllOrdersPage } from '../../features/orders/all-orders-page';

export const Route = createFileRoute('/_app/orders/all')({
  staticData: { crumb: 'All orders' },
  component: AllOrdersPage,
});
