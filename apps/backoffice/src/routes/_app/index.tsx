import { Can } from '@demo/ui/permissions';
import { createFileRoute } from '@tanstack/react-router';
import { Dashboard } from '../../features/reports/dashboard';
import { readPeriod } from '../../features/reports/period';
import { useSession } from '../../shared/session-provider';

export const Route = createFileRoute('/_app/')({
  validateSearch: readPeriod,
  component: HomePage,
});

function HomePage() {
  const { me, storeId } = useSession();
  const period = Route.useSearch();
  const navigate = Route.useNavigate();
  const store = me.stores.open.find(({ id }) => id === storeId);
  return (
    <>
      <div className="flex flex-col gap-2">
        <h1 className="text-2xl font-semibold">{me.restaurant}</h1>
        <p>
          Welcome, {me.displayName}. You are looking at{' '}
          {store ? store.name : me.stores.allStores ? 'all stores' : 'all your stores'}.
        </p>
      </div>
      <Can permission="reports.read">
        <Dashboard
          period={period}
          onPeriodChange={(search) => void navigate({ search, resetScroll: false })}
        />
      </Can>
    </>
  );
}
