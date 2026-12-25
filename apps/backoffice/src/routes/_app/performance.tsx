import { createFileRoute } from '@tanstack/react-router';
import { PerformancePage } from '../../features/performance/performance-page';
import { readComparison } from '../../features/performance/performance-query';
import { requirePermission } from '../../shared/session';

export const Route = createFileRoute('/_app/performance')({
  staticData: { crumb: 'Performance' },
  validateSearch: readComparison,
  beforeLoad: requirePermission('performance.run'),
  component: PerformanceRoute,
});

function PerformanceRoute() {
  const search = Route.useSearch();
  const navigate = Route.useNavigate();
  return (
    <PerformancePage
      search={search}
      onSearchChange={(next) =>
        void navigate({ search: readComparison({ ...next }), resetScroll: false })
      }
    />
  );
}
