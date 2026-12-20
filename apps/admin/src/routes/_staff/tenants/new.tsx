import { createFileRoute } from '@tanstack/react-router';
import { CreateTenant } from '../../../features/tenants/create-tenant';

export const Route = createFileRoute('/_staff/tenants/new')({ component: CreateTenant });
