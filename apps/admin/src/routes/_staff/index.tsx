import { Banner } from '@demo/ui/banner';
import { DataTable, dataTableColumns } from '@demo/ui/data-table';
import { useQuery } from '@tanstack/react-query';
import { createFileRoute } from '@tanstack/react-router';
import { tenantsQuery, type TenantSummary } from '../../features/tenants/tenants-query';

export const Route = createFileRoute('/_staff/')({ component: TenantsPage });

const helper = dataTableColumns<TenantSummary>();
const columns = helper.columns([
  helper.accessor('name', { header: 'Restaurant' }),
  helper.accessor('slug', { header: 'Slug' }),
  helper.accessor('storeCount', { header: 'Stores' }),
  helper.accessor('status', {
    header: 'Status',
    cell: (info) => (info.getValue() === 'active' ? 'Active' : 'Suspended'),
  }),
]);

const noTenants: TenantSummary[] = [];

function TenantsPage() {
  const tenants = useQuery(tenantsQuery());

  return (
    <div className="flex max-w-5xl flex-col gap-6">
      <div>
        <h1 className="text-3xl font-semibold">Tenants</h1>
        <p className="text-muted-foreground mt-1">Every restaurant on the platform.</p>
      </div>
      {tenants.isPending ? (
        <p role="status">Loading tenants…</p>
      ) : tenants.isError ? (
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
