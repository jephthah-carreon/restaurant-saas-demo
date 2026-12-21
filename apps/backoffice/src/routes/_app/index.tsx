import { createFileRoute } from '@tanstack/react-router';
import { useSession } from '../../shared/session-provider';

export const Route = createFileRoute('/_app/')({ component: HomePage });

function HomePage() {
  const { me, storeId } = useSession();
  const store = me.stores.open.find(({ id }) => id === storeId);
  return (
    <div className="flex flex-col gap-2">
      <h1 className="text-2xl font-semibold">{me.restaurant}</h1>
      <p>
        Welcome, {me.displayName}. You are looking at{' '}
        {store ? store.name : me.stores.allStores ? 'all stores' : 'all your stores'}.
      </p>
    </div>
  );
}
