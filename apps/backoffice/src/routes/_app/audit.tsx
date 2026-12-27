import { createFileRoute } from '@tanstack/react-router';
import { AuditLogPage } from '../../features/audit/audit-log-page';
import { requirePermission } from '../../shared/session';

export const Route = createFileRoute('/_app/audit')({
  staticData: { crumb: 'Audit log' },
  beforeLoad: requirePermission('audit.read', { allStores: true }),
  component: AuditLogPage,
});
