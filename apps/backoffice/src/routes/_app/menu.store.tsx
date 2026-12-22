import { createFileRoute } from '@tanstack/react-router';
import { StoreMenuPage } from '../../features/menu/store-menu-page';

export const Route = createFileRoute('/_app/menu/store')({
  staticData: { crumb: 'Store prices and stock' },
  component: StoreMenuPage,
});
