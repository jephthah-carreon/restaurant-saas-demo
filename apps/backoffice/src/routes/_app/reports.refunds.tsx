import { createFileRoute } from '@tanstack/react-router';
import { RefundReportPage } from '../../features/reports/report-pages';
import { periodOf, withCombos } from '../../features/reports/period';

export const Route = createFileRoute('/_app/reports/refunds')({
  staticData: { crumb: 'Refunds and discounts' },
  component: ReportRoute,
});

function ReportRoute() {
  const navigate = Route.useNavigate();
  const search = Route.useSearch();
  return (
    <RefundReportPage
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
