import { createFileRoute } from '@tanstack/react-router';
import { ProductReportPage } from '../../features/reports/report-pages';

export const Route = createFileRoute('/_app/reports/products')({
  staticData: { crumb: 'Products' },
  component: ReportRoute,
});

function ReportRoute() {
  const navigate = Route.useNavigate();
  return (
    <ProductReportPage
      period={Route.useSearch()}
      onPeriodChange={(search) => void navigate({ search, resetScroll: false })}
    />
  );
}
