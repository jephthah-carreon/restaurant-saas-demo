import { PageTitle } from '@demo/ui/page-title';
import { Banner } from '@demo/ui/banner';
import { DataTable, dataTableColumns } from '@demo/ui/data-table';
import { useQuery } from '@tanstack/react-query';
import { Link, createFileRoute } from '@tanstack/react-router';
import { marketNames, statusNames } from '../../features/tenants/tenant-labels';
import { tenantsQuery, type TenantSummary } from '../../features/tenants/tenants-query';
import { VisitorRestaurantSection } from '../../features/visitor-restaurant/visitor-restaurant-section';
import { platformSessionQuery } from '../../shared/session';

export const Route = createFileRoute('/_staff/')({ component: TenantsPage });

const helper = dataTableColumns<TenantSummary>();
const columns = helper.columns([
  helper.accessor('name', {
    header: 'Restaurant',
    cell: (info) => (
      <Link
        to="/tenants/$tenantId"
        params={{ tenantId: info.row.original.id }}
        className="font-medium underline-offset-4 hover:underline"
      >
        {info.getValue()}
      </Link>
    ),
  }),
  helper.accessor('slug', { header: 'Slug' }),
  helper.accessor('market', { header: 'Market', cell: (info) => marketNames[info.getValue()] }),
  helper.accessor('storeCount', {
    header: 'Stores',
    cell: (info) => info.getValue() ?? 'Own database',
  }),
  helper.accessor('status', { header: 'Status', cell: (info) => statusNames[info.getValue()] }),
]);

const noTenants: TenantSummary[] = [];

function TenantsPage() {
  const tenants = useQuery(tenantsQuery());
  const session = useQuery(platformSessionQuery());

  return (
    <div className="flex max-w-5xl flex-col gap-6">
      <div className="flex flex-wrap items-end justify-between gap-4">
        <div>
          <PageTitle>Tenants · Admin</PageTitle>
          <h1 className="text-3xl font-semibold">Tenants</h1>
          <p className="text-muted-foreground mt-1">Every restaurant on the platform.</p>
        </div>
        {session.data?.isDemo === false ? (
          <Link
            to="/tenants/new"
            className="bg-primary text-primary-foreground hover:bg-primary/90 focus-visible:outline-ring inline-flex h-10 items-center rounded-md px-4 text-sm font-medium focus-visible:outline-2 focus-visible:outline-offset-2"
          >
            New tenant
          </Link>
        ) : null}
      </div>
      {session.data?.isDemo ? <VisitorRestaurantSection /> : null}
      {tenants.isPending ? (
        <p role="status">Loading tenants…</p>
      ) : tenants.isError && tenants.data === undefined ? (
        <Banner.Danger>The tenant list didn't load. Refresh the page to try again.</Banner.Danger>
      ) : (
        <DataTable.Root data={tenants.data ?? noTenants} columns={columns}>
          <DataTable.Table caption="Tenants" />
          <DataTable.Empty>No tenants yet.</DataTable.Empty>
        </DataTable.Root>
      )}
    </div>
  );
}
