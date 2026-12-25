import { createFileRoute } from '@tanstack/react-router';
import { DayReportPage } from '../../features/reports/report-pages';
import { periodOf, withCombos } from '../../features/reports/period';

export const Route = createFileRoute('/_app/reports/')({
  component: ReportRoute,
});

function ReportRoute() {
  const navigate = Route.useNavigate();
  const search = Route.useSearch();
  return (
    <DayReportPage
      period={periodOf(search)}
      onPeriodChange={(period) =>
        void navigate({
          search: withCombos(period, search.combos === 'whole'),
          resetScroll: false,
        })
      }
    />
  );
}
