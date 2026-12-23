import { createFileRoute } from '@tanstack/react-router';
import { TablesPage } from '../../features/tables/tables-page';
import { requirePermission } from '../../shared/session';

export const Route = createFileRoute('/_app/tables')({
  staticData: { crumb: 'Tables' },
  beforeLoad: requirePermission('stores.read'),
  component: TablesPage,
});
