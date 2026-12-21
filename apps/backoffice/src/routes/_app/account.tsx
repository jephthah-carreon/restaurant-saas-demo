import { createFileRoute } from '@tanstack/react-router';
import { mfaQuery } from '../../features/mfa/mfa-query';
import { MfaSection } from '../../features/mfa/mfa-section';
import { SessionsSection, sessionsQuery } from '../../features/sessions/sessions-section';

export const Route = createFileRoute('/_app/account')({
  staticData: { crumb: 'Your account' },
  loader: ({ context: { queryClient } }) =>
    Promise.all([
      queryClient.ensureQueryData(mfaQuery()),
      queryClient.ensureQueryData(sessionsQuery()),
    ]),
  component: AccountPage,
});

function AccountPage() {
  return (
    <div className="flex max-w-2xl flex-col gap-10">
      <h1 className="text-2xl font-semibold">Your account</h1>
      <MfaSection />
      <SessionsSection />
    </div>
  );
}
