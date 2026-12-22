import { createFileRoute } from '@tanstack/react-router';
import { HoursPage } from '../../features/hours/hours-page';
import { requirePermission } from '../../shared/session';

export const Route = createFileRoute('/_app/hours')({
  staticData: { crumb: 'Opening hours' },
  beforeLoad: requirePermission('stores.read'),
  component: HoursPage,
});
