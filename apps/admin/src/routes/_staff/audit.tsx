import { createFileRoute } from '@tanstack/react-router';
import { PlatformAuditPage } from '../../features/audit/audit-log-page';

export const Route = createFileRoute('/_staff/audit')({ component: PlatformAuditPage });
