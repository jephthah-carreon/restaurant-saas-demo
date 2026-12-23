import { createFileRoute } from '@tanstack/react-router';
import { TaxesPage } from '../../../features/taxes/taxes-page';
import { requirePermission } from '../../../shared/session';

export const Route = createFileRoute('/_app/settings/taxes')({
  staticData: { crumb: 'Taxes' },
  beforeLoad: requirePermission('settings.read'),
  component: TaxesPage,
});
