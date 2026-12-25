import { createFileRoute } from '@tanstack/react-router';
import { RefundReportPage } from '../../features/reports/report-pages';

export const Route = createFileRoute('/_app/reports/refunds')({
  staticData: { crumb: 'Refunds and discounts' },
  component: ReportRoute,
});

function ReportRoute() {
  const navigate = Route.useNavigate();
  return (
    <RefundReportPage
      period={Route.useSearch()}
      onPeriodChange={(search) => void navigate({ search, resetScroll: false })}
    />
  );
}
