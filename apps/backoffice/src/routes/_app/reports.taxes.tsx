import { createFileRoute } from '@tanstack/react-router';
import { TaxReportPage } from '../../features/reports/report-pages';

export const Route = createFileRoute('/_app/reports/taxes')({
  staticData: { crumb: 'Taxes' },
  component: ReportRoute,
});

function ReportRoute() {
  const navigate = Route.useNavigate();
  return (
    <TaxReportPage
      period={Route.useSearch()}
      onPeriodChange={(search) => void navigate({ search, resetScroll: false })}
    />
  );
}
