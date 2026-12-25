import { createFileRoute } from '@tanstack/react-router';
import { ProductReportPage } from '../../features/reports/report-pages';
import { periodOf, withCombos } from '../../features/reports/period';

export const Route = createFileRoute('/_app/reports/products')({
  staticData: { crumb: 'Products' },
  component: ReportRoute,
});

function ReportRoute() {
  const navigate = Route.useNavigate();
  const search = Route.useSearch();
  const combos = search.combos ?? 'parts';
  const period = periodOf(search);
  const show = (next: typeof period, counting: typeof combos | 'parts') =>
    void navigate({ search: withCombos(next, counting === 'whole'), resetScroll: false });
  return (
    <ProductReportPage
      period={period}
      onPeriodChange={(next) => show(next, combos)}
      combos={combos}
      onCombosChange={(next) => show(period, next)}
    />
  );
}
