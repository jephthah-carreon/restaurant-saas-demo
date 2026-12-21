import { createFileRoute } from '@tanstack/react-router';
import {
  SecuritySettings,
  securitySettingsQuery,
} from '../../../features/settings/security-settings';

export const Route = createFileRoute('/_app/settings/security')({
  staticData: { crumb: 'Security' },
  loader: ({ context: { queryClient } }) => queryClient.ensureQueryData(securitySettingsQuery()),
  component: SecurityPage,
});

function SecurityPage() {
  return (
    <div className="flex max-w-2xl flex-col gap-6">
      <h1 className="text-2xl font-semibold">Security</h1>
      <SecuritySettings />
    </div>
  );
}
