import { createFileRoute } from '@tanstack/react-router';
import { TaxReportPage } from '../../features/reports/report-pages';
import { periodOf, withCombos } from '../../features/reports/period';

export const Route = createFileRoute('/_app/reports/taxes')({
  staticData: { crumb: 'Taxes' },
  component: ReportRoute,
});

function ReportRoute() {
  const navigate = Route.useNavigate();
  const search = Route.useSearch();
  return (
    <TaxReportPage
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
