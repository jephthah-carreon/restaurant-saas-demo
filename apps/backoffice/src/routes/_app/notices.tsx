import { createFileRoute } from '@tanstack/react-router';
import { noticesQuery } from '../../features/notices/notices-query';
import { NoticesPage } from '../../features/notices/notices-page';
import { requirePermission } from '../../shared/session';

export const Route = createFileRoute('/_app/notices')({
  staticData: { crumb: 'Notices' },
  beforeLoad: requirePermission('audit.read', { allStores: true }),
  loader: ({ context }) => context.queryClient.ensureQueryData(noticesQuery()),
  component: NoticesPage,
});
