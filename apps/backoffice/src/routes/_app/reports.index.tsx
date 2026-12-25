import { createFileRoute } from '@tanstack/react-router';
import { DayReportPage } from '../../features/reports/report-pages';

export const Route = createFileRoute('/_app/reports/')({
  component: ReportRoute,
});

function ReportRoute() {
  const navigate = Route.useNavigate();
  return (
    <DayReportPage
      period={Route.useSearch()}
      onPeriodChange={(search) => void navigate({ search, resetScroll: false })}
    />
  );
}
