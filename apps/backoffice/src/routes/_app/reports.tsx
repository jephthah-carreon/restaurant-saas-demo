import { createFileRoute } from '@tanstack/react-router';
import { readReportSearch } from '../../features/reports/period';
import { ReportsLayout } from '../../features/reports/reports-layout';
import { requirePermission } from '../../shared/session';

export const Route = createFileRoute('/_app/reports')({
  staticData: { crumb: 'Reports' },
  validateSearch: readReportSearch,
  beforeLoad: requirePermission('reports.read'),
  component: ReportsLayout,
});
