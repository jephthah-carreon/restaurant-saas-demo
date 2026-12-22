import { createFileRoute } from '@tanstack/react-router';
import { TenantDetail } from '../../../features/tenants/tenant-detail';

export const Route = createFileRoute('/_staff/tenants/$tenantId')({ component: TenantPage });

function TenantPage() {
  const { tenantId } = Route.useParams();
  return <TenantDetail key={tenantId} tenantId={tenantId} />;
}
