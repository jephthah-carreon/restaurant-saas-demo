import { createFileRoute } from '@tanstack/react-router';
import { MenuPage } from '../../features/menu/menu-page';
import { menuQuery } from '../../features/menu/menu-query';
import { requirePermission } from '../../shared/session';

export const Route = createFileRoute('/_app/menu')({
  staticData: { crumb: 'Menu' },
  beforeLoad: requirePermission('menus.read'),
  loader: ({ context: { queryClient } }) => queryClient.ensureQueryData(menuQuery()),
  component: MenuPage,
});
