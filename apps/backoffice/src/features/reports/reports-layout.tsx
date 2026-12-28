import { Button } from '@demo/ui/button';
import { Link, Outlet } from '@tanstack/react-router';
import { useSession } from '../../shared/session-provider';

const reports = [
  { to: '/reports', name: 'Sales by day' },
  { to: '/reports/products', name: 'Products' },
  { to: '/reports/taxes', name: 'Taxes' },
  { to: '/reports/refunds', name: 'Refunds and discounts' },
] as const;

const storeNames = new Intl.ListFormat(undefined, { type: 'conjunction' });

/** The reports, which keep the period when going from one to another. */
export function ReportsLayout() {
  const { me, storeId } = useSession();
  const store = me.stores.open.find(({ id }) => id === storeId);
  const stores = me.stores.allStores
    ? 'all stores'
    : storeNames.format(me.stores.open.map(({ name }) => name));

  return (
    <>
      <div className="flex flex-wrap items-start justify-between gap-4">
        <h1 className="text-2xl font-semibold">Reports</h1>
        <Button variant="secondary" className="print:hidden" onClick={() => window.print()}>
          Print
        </Button>
      </div>
      {/* On paper there is no store switcher to say it. */}
      <p className="hidden print:block">{`${me.restaurant}, ${store ? store.name : stores}`}</p>
      <nav aria-label="Reports" className="print:hidden">
        <ul className="border-border flex flex-wrap gap-x-6 gap-y-2 border-b">
          {reports.map(({ to, name }) => (
            <li key={to}>
              <Link
                to={to}
                search={(period) => period}
                activeOptions={{ exact: true, includeSearch: false }}
                className="aria-[current=page]:border-foreground block border-b-2 border-transparent py-2 aria-[current=page]:font-medium"
              >
                {name}
              </Link>
            </li>
          ))}
        </ul>
      </nav>
      <Outlet />
    </>
  );
}
