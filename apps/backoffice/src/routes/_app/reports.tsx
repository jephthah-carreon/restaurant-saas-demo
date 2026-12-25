import { createFileRoute } from '@tanstack/react-router';
import { readPeriod } from '../../features/reports/period';
import { ReportsLayout } from '../../features/reports/reports-layout';
import { requirePermission } from '../../shared/session';

export const Route = createFileRoute('/_app/reports')({
  staticData: { crumb: 'Reports' },
  validateSearch: readPeriod,
  beforeLoad: requirePermission('reports.read'),
  component: ReportsLayout,
});
